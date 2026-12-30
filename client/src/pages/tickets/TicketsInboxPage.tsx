import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import type { MouseEvent } from 'react';
import {
  AlertCircle,
  ChevronLeft,
  ChevronRight,
  FilterX,
  Inbox,
  Plus,
  RefreshCw,
  Search,
  UserCheck,
} from 'lucide-react';
import { Link, useLocation, useNavigate, useSearchParams } from 'react-router-dom';
import { categoriesApi } from '../../api/categoriesApi';
import { extractApiError } from '../../api/problemDetails';
import { ticketsApi } from '../../api/ticketsApi';
import {
  SlaStatusBadge,
  TicketPriorityBadge,
  TicketStatusBadge,
} from '../../components/tickets/TicketBadges';
import { useAuth } from '../../context/useAuth';
import { useSignalR } from '../../context/useSignalR';
import type {
  AssignableAgentDto,
  CategoryDto,
  PagedResult,
  TicketFilterParams,
  TicketPriority,
  TicketStatus,
  TicketSummaryDto,
} from '../../types/tickets';
import {
  formatSlaSummary,
  formatTicketPriority,
  formatTicketStatus,
} from '../../utils/ticketFormatting';
import { canAssignTicket } from '../../utils/ticketStateMachine';

type StaffInboxTab = 'assigned' | 'unassigned' | 'all';

const PAGE_SIZE = 20;
const SEARCH_DEBOUNCE_MS = 350;
const SIGNALR_REFRESH_DEBOUNCE_MS = 350;

const TICKET_STATUS_OPTIONS: readonly TicketStatus[] = [
  'Nuevo',
  'Asignado',
  'EnProgreso',
  'EnEsperaCliente',
  'Resuelto',
  'Cerrado',
];

const TICKET_PRIORITY_OPTIONS: readonly TicketPriority[] = [
  'Baja',
  'Media',
  'Alta',
  'Critica',
];

const STAFF_TABS: ReadonlyArray<{ id: StaffInboxTab; label: string }> = [
  { id: 'assigned', label: 'Mis asignados' },
  { id: 'unassigned', label: 'Cola general (Sin asignar)' },
  { id: 'all', label: 'Todos los tickets' },
];

function isValidStatus(value: string | null): value is TicketStatus {
  return value !== null && (TICKET_STATUS_OPTIONS as readonly string[]).includes(value);
}

function isValidPriority(value: string | null): value is TicketPriority {
  return value !== null && (TICKET_PRIORITY_OPTIONS as readonly string[]).includes(value);
}

function parseStaffTab(value: string | null): StaffInboxTab {
  if (value === 'unassigned' || value === 'all' || value === 'assigned') {
    return value;
  }
  return 'assigned';
}

function parsePositiveInt(value: string | null): number | undefined {
  if (!value) {
    return undefined;
  }
  const parsed = Number.parseInt(value, 10);
  return Number.isFinite(parsed) && parsed > 0 ? parsed : undefined;
}

export function TicketsInboxPage() {
  const { user } = useAuth();
  const { subscribe } = useSignalR();
  const location = useLocation();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();

  const isStaff = user?.role === 'Agente' || user?.role === 'Administrador';
  const currentUserId = user?.id ?? '';

  const activeTab: StaffInboxTab = isStaff
    ? parseStaffTab(searchParams.get('tab'))
    : 'all';

  const rawStatus = searchParams.get('status');
  const statusFilter: TicketStatus | '' = isValidStatus(rawStatus) ? rawStatus : '';

  const rawPriority = searchParams.get('priority');
  const priorityFilter: TicketPriority | '' = isValidPriority(rawPriority)
    ? rawPriority
    : '';

  const categoryIdFilter = parsePositiveInt(searchParams.get('categoryId'));
  const assignedAgentFilter =
    isStaff && activeTab === 'all'
      ? (searchParams.get('assignedAgentId')?.trim() ?? '')
      : '';
  const urlSearch = searchParams.get('search') ?? '';
  const page = parsePositiveInt(searchParams.get('page')) ?? 1;

  const [searchDraft, setSearchDraft] = useState<{
    syncedUrlSearch: string;
    value: string;
  }>({
    syncedUrlSearch: urlSearch,
    value: urlSearch,
  });

  const searchInputValue =
    searchDraft.syncedUrlSearch === urlSearch ? searchDraft.value : urlSearch;

  const [categories, setCategories] = useState<CategoryDto[]>([]);
  const [assignableAgents, setAssignableAgents] = useState<AssignableAgentDto[]>([]);
  const [fetchState, setFetchState] = useState<{
    loadedKey: string | null;
    data: PagedResult<TicketSummaryDto> | null;
    error: string | null;
    manualLoading: boolean;
  }>({
    loadedKey: null,
    data: null,
    error: null,
    manualLoading: false,
  });
  const [actionBanner, setActionBanner] = useState<{
    tone: 'warning' | 'error';
    message: string;
  } | null>(null);
  const [assigningTicketId, setAssigningTicketId] = useState<string | null>(null);

  const requestCounterRef = useRef(0);

  const updateQueryParams = useCallback(
    (updates: Record<string, string | null>, replace = false) => {
      setSearchParams(
        (prev) => {
          const next = new URLSearchParams(prev);
          for (const [key, value] of Object.entries(updates)) {
            if (value === null || value === '') {
              next.delete(key);
            } else {
              next.set(key, value);
            }
          }
          return next;
        },
        { replace },
      );
    },
    [setSearchParams],
  );

  // Debounce del campo de búsqueda (350 ms)
  useEffect(() => {
    const trimmedInput = searchInputValue.trim();
    if (trimmedInput === urlSearch.trim()) {
      return;
    }

    const timerId = window.setTimeout(() => {
      updateQueryParams(
        {
          search: trimmedInput || null,
          page: '1',
        },
        true,
      );
    }, SEARCH_DEBOUNCE_MS);

    return () => {
      window.clearTimeout(timerId);
    };
  }, [searchInputValue, urlSearch, updateQueryParams]);

  // Carga inicial de catálogos (categorías y agentes asignables para Staff)
  useEffect(() => {
    let isActive = true;

    void categoriesApi
      .getCategories(false)
      .then((data) => {
        if (isActive) {
          setCategories(data);
        }
      })
      .catch(() => {
        // Si falla el catálogo auxiliar, el listado de tickets sigue siendo operativo.
      });

    if (isStaff) {
      void ticketsApi
        .getAssignableAgents()
        .then((agents) => {
          if (isActive) {
            setAssignableAgents(agents);
          }
        })
        .catch(() => {
          // Selector de agentes quedará vacío si falla temporalmente.
        });
    }

    return () => {
      isActive = false;
    };
  }, [isStaff]);

  const filterParams = useMemo<TicketFilterParams>(() => {
    const params: TicketFilterParams = {
      page,
      pageSize: PAGE_SIZE,
    };

    if (statusFilter) {
      params.status = statusFilter;
    }

    if (priorityFilter) {
      params.priority = priorityFilter;
    }

    if (categoryIdFilter) {
      params.categoryId = categoryIdFilter;
    }

    if (urlSearch.trim().length > 0) {
      params.search = urlSearch.trim();
    }

    if (isStaff) {
      if (activeTab === 'assigned' && currentUserId) {
        params.assignedAgentId = currentUserId;
      } else if (activeTab === 'unassigned') {
        params.unassignedOnly = true;
      } else if (activeTab === 'all' && assignedAgentFilter) {
        params.assignedAgentId = assignedAgentFilter;
      }
    }

    return params;
  }, [
    page,
    statusFilter,
    priorityFilter,
    categoryIdFilter,
    urlSearch,
    isStaff,
    activeTab,
    currentUserId,
    assignedAgentFilter,
  ]);

  const filterQueryKey = useMemo(
    () => JSON.stringify(filterParams),
    [filterParams],
  );

  const isLoading =
    fetchState.manualLoading || fetchState.loadedKey !== filterQueryKey;
  const ticketsPage = fetchState.data;
  const errorMessage =
    fetchState.loadedKey === filterQueryKey ? fetchState.error : null;

  const reloadTickets = useCallback(
    async (options: { showSkeleton?: boolean } = {}) => {
      const requestId = ++requestCounterRef.current;

      if (options.showSkeleton) {
        setFetchState((prev) => ({
          ...prev,
          error: null,
          manualLoading: true,
        }));
      }

      try {
        const result = await ticketsApi.getTickets(filterParams);
        if (requestId !== requestCounterRef.current) {
          return;
        }

        setFetchState({
          loadedKey: filterQueryKey,
          data: result,
          error: null,
          manualLoading: false,
        });
      } catch (error) {
        if (requestId !== requestCounterRef.current) {
          return;
        }

        const apiError = extractApiError(error);
        setFetchState((prev) => ({
          loadedKey: filterQueryKey,
          data: prev.data,
          error: apiError.message,
          manualLoading: false,
        }));
      }
    },
    [filterParams, filterQueryKey],
  );

  useEffect(() => {
    const requestId = ++requestCounterRef.current;

    void ticketsApi
      .getTickets(filterParams)
      .then((result) => {
        if (requestId !== requestCounterRef.current) {
          return;
        }
        setFetchState({
          loadedKey: filterQueryKey,
          data: result,
          error: null,
          manualLoading: false,
        });
      })
      .catch((error: unknown) => {
        if (requestId !== requestCounterRef.current) {
          return;
        }
        const apiError = extractApiError(error);
        setFetchState((prev) => ({
          loadedKey: filterQueryKey,
          data: prev.data,
          error: apiError.message,
          manualLoading: false,
        }));
      });
  }, [filterParams, filterQueryKey]);

  // Recarga debounced en tiempo real con SignalR conservando pestaña, filtros y página
  useEffect(() => {
    let debounceTimer: number | null = null;

    const scheduleRefresh = () => {
      if (debounceTimer !== null) {
        window.clearTimeout(debounceTimer);
      }

      debounceTimer = window.setTimeout(() => {
        debounceTimer = null;
        void reloadTickets({ showSkeleton: false });
      }, SIGNALR_REFRESH_DEBOUNCE_MS);
    };

    const unsubscribers = [
      subscribe('TicketCreated', scheduleRefresh),
      subscribe('TicketUpdated', scheduleRefresh),
      subscribe('TicketAssigned', scheduleRefresh),
      subscribe('TicketStatusChanged', scheduleRefresh),
      subscribe('SlaAlertTriggered', scheduleRefresh),
      subscribe('reconnected', scheduleRefresh),
    ];

    return () => {
      if (debounceTimer !== null) {
        window.clearTimeout(debounceTimer);
      }
      for (const unsubscribe of unsubscribers) {
        unsubscribe();
      }
    };
  }, [subscribe, reloadTickets]);

  const hasActiveFilters = Boolean(
    urlSearch.trim() ||
      statusFilter ||
      priorityFilter ||
      categoryIdFilter ||
      (isStaff && activeTab === 'all' && assignedAgentFilter),
  );

  const currentLocationPath = `${location.pathname}${location.search}`;

  function handleTabChange(nextTab: StaffInboxTab) {
    setActionBanner(null);
    updateQueryParams({
      tab: nextTab,
      assignedAgentId: nextTab === 'all' ? assignedAgentFilter || null : null,
      page: '1',
    });
  }

  function handleClearFilters() {
    setActionBanner(null);
    setSearchDraft({ syncedUrlSearch: '', value: '' });
    updateQueryParams({
      search: null,
      status: null,
      priority: null,
      categoryId: null,
      assignedAgentId: null,
      page: '1',
    });
  }

  function handleOpenTicket(ticketId: string) {
    navigate(`/tickets/${ticketId}`, {
      state: { from: currentLocationPath },
    });
  }

  async function handleQuickSelfAssign(
    event: MouseEvent<HTMLButtonElement>,
    ticket: TicketSummaryDto,
  ) {
    event.stopPropagation();

    if (!user || assigningTicketId) {
      return;
    }

    setActionBanner(null);
    setAssigningTicketId(ticket.id);

    try {
      await ticketsApi.assignTicket(ticket.id, {
        agentId: user.id,
        rowVersion: ticket.rowVersion,
      });
      await reloadTickets({ showSkeleton: false });
    } catch (error) {
      const apiError = extractApiError(error);
      if (apiError.status === 409) {
        setActionBanner({
          tone: 'warning',
          message: `El ticket ${ticket.folio} fue actualizado por otro agente. Se recargó la bandeja con los datos más recientes.`,
        });
        await reloadTickets({ showSkeleton: false });
      } else {
        setActionBanner({
          tone: 'error',
          message: apiError.message,
        });
      }
    } finally {
      setAssigningTicketId(null);
    }
  }

  const items = ticketsPage?.items ?? [];
  const totalCount = ticketsPage?.totalCount ?? 0;
  const totalPages = ticketsPage?.totalPages ?? 0;
  const currentPage = ticketsPage?.page ?? page;
  const currentPageSize = ticketsPage?.pageSize ?? PAGE_SIZE;

  const startItem = totalCount === 0 ? 0 : (currentPage - 1) * currentPageSize + 1;
  const endItem =
    totalCount === 0 ? 0 : Math.min(currentPage * currentPageSize, totalCount);

  return (
    <div className="flex flex-col gap-6">
      {/* Cabecera de página */}
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <div>
          <h1 className="text-headline-lg-mobile text-on-surface lg:text-headline-lg">
            {isStaff ? 'Bandeja de Tickets' : 'Mis Tickets'}
          </h1>
          <p className="mt-1 text-body-sm text-on-surface-subtle">
            {isStaff
              ? 'Gestiona tus tickets asignados, la cola general sin asignar y el listado operativo.'
              : 'Consulta el avance, estado SLA y respuestas de tus solicitudes de soporte.'}
          </p>
        </div>

        <Link
          to="/tickets/new"
          state={{ from: currentLocationPath }}
          className="inline-flex shrink-0 items-center justify-center gap-2 self-start rounded-sm bg-primary px-4 py-2 text-label-lg text-on-primary transition-colors duration-150 ease-state-change hover:bg-primary-hover focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary focus-visible:ring-offset-2 sm:self-auto"
        >
          <Plus className="h-4 w-4" aria-hidden="true" />
          <span>Nuevo Ticket</span>
        </Link>
      </div>

      {/* Pestañas operativas exclusivas de Agente / Administrador */}
      {isStaff ? (
        <div
          role="tablist"
          aria-label="Vistas de bandeja operativa"
          className="flex flex-wrap items-center gap-2 border-b border-border-subtle pb-3"
        >
          {STAFF_TABS.map((tab) => {
            const isSelected = activeTab === tab.id;
            return (
              <button
                key={tab.id}
                type="button"
                role="tab"
                aria-selected={isSelected}
                onClick={() => handleTabChange(tab.id)}
                className={`rounded-sm px-3.5 py-2 text-label-lg transition-colors duration-150 ease-state-change focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary ${
                  isSelected
                    ? 'bg-primary text-on-primary'
                    : 'border border-border-subtle bg-surface text-on-surface-subtle hover:bg-surface-subtle hover:text-on-surface'
                }`}
              >
                {tab.label}
              </button>
            );
          })}
        </div>
      ) : null}

      {/* Barra compacta de filtros */}
      <section
        aria-label="Filtros de tickets"
        className="rounded-default border border-border-subtle bg-surface p-4"
      >
        <div className="flex flex-col gap-3 lg:flex-row lg:flex-wrap lg:items-end">
          {/* Buscador por folio o título */}
          <div className="min-w-56 flex-1">
            <label
              htmlFor="inbox-filter-search"
              className="mb-1 block text-label-md text-on-surface-subtle"
            >
              Buscar por folio o título
            </label>
            <div className="relative flex items-center">
              <Search
                className="pointer-events-none absolute left-3 h-4 w-4 text-on-surface-muted"
                aria-hidden="true"
              />
              <input
                id="inbox-filter-search"
                type="search"
                value={searchInputValue}
                onChange={(event) => {
                  setSearchDraft({
                    syncedUrlSearch: urlSearch,
                    value: event.target.value,
                  });
                }}
                placeholder="Ej. TCK-2026-0001 o VPN..."
                className="w-full rounded-sm border border-border-subtle bg-surface py-2 pl-9 pr-3 text-body-md text-on-surface placeholder:text-on-surface-muted transition-colors duration-150 ease-state-change focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary"
              />
            </div>
          </div>

          {/* Selector de Estado */}
          <div className="w-full sm:w-44 lg:w-44">
            <label
              htmlFor="inbox-filter-status"
              className="mb-1 block text-label-md text-on-surface-subtle"
            >
              Estado
            </label>
            <select
              id="inbox-filter-status"
              value={statusFilter}
              onChange={(event) =>
                updateQueryParams({
                  status: event.target.value || null,
                  page: '1',
                })
              }
              className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface transition-colors duration-150 ease-state-change focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary"
            >
              <option value="">Todos</option>
              {TICKET_STATUS_OPTIONS.map((statusOption) => (
                <option key={statusOption} value={statusOption}>
                  {formatTicketStatus(statusOption)}
                </option>
              ))}
            </select>
          </div>

          {/* Selector de Prioridad */}
          <div className="w-full sm:w-36 lg:w-36">
            <label
              htmlFor="inbox-filter-priority"
              className="mb-1 block text-label-md text-on-surface-subtle"
            >
              Prioridad
            </label>
            <select
              id="inbox-filter-priority"
              value={priorityFilter}
              onChange={(event) =>
                updateQueryParams({
                  priority: event.target.value || null,
                  page: '1',
                })
              }
              className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface transition-colors duration-150 ease-state-change focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary"
            >
              <option value="">Todas</option>
              {TICKET_PRIORITY_OPTIONS.map((priorityOption) => (
                <option key={priorityOption} value={priorityOption}>
                  {formatTicketPriority(priorityOption)}
                </option>
              ))}
            </select>
          </div>

          {/* Selector de Categoría */}
          <div className="w-full sm:w-48 lg:w-48">
            <label
              htmlFor="inbox-filter-category"
              className="mb-1 block text-label-md text-on-surface-subtle"
            >
              Categoría
            </label>
            <select
              id="inbox-filter-category"
              value={categoryIdFilter ? String(categoryIdFilter) : ''}
              onChange={(event) =>
                updateQueryParams({
                  categoryId: event.target.value || null,
                  page: '1',
                })
              }
              className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface transition-colors duration-150 ease-state-change focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary"
            >
              <option value="">Todas</option>
              {categories.map((category) => (
                <option key={category.id} value={String(category.id)}>
                  {category.name}
                </option>
              ))}
            </select>
          </div>

          {/* Selector de Agente (solo Staff en pestaña Todos) */}
          {isStaff && activeTab === 'all' ? (
            <div className="w-full sm:w-48 lg:w-48">
              <label
                htmlFor="inbox-filter-agent"
                className="mb-1 block text-label-md text-on-surface-subtle"
              >
                Agente
              </label>
              <select
                id="inbox-filter-agent"
                value={assignedAgentFilter}
                onChange={(event) =>
                  updateQueryParams({
                    assignedAgentId: event.target.value || null,
                    page: '1',
                  })
                }
                className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface transition-colors duration-150 ease-state-change focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary"
              >
                <option value="">Todos</option>
                {assignableAgents.map((agent) => (
                  <option key={agent.id} value={agent.id}>
                    {agent.fullName}
                  </option>
                ))}
              </select>
            </div>
          ) : null}

          {/* Botón Limpiar filtros */}
          <div className="shrink-0">
            <button
              type="button"
              onClick={handleClearFilters}
              className="inline-flex w-full items-center justify-center gap-1.5 rounded-sm border border-border-subtle bg-surface px-3 py-2 text-label-lg text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary lg:w-auto"
            >
              <FilterX
                className="h-4 w-4 text-on-surface-subtle"
                aria-hidden="true"
              />
              <span>Limpiar filtros</span>
            </button>
          </div>
        </div>
      </section>

      {/* Banner de aviso por conflicto 409 o error en autoasignación */}
      {actionBanner ? (
        <div
          role="alert"
          className={`flex items-center justify-between gap-3 rounded-sm border px-4 py-3 text-body-sm ${
            actionBanner.tone === 'warning'
              ? 'border-accent bg-accent-bg text-on-accent-bg'
              : 'border-status-sla-breached bg-status-sla-breached-bg text-on-status-sla-breached-bg'
          }`}
        >
          <div className="flex items-center gap-2">
            <AlertCircle className="h-4 w-4 shrink-0" aria-hidden="true" />
            <span>{actionBanner.message}</span>
          </div>
          <button
            type="button"
            onClick={() => setActionBanner(null)}
            className="shrink-0 rounded-sm px-2 py-0.5 text-label-md underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
          >
            Cerrar
          </button>
        </div>
      ) : null}

      {/* Error de carga */}
      {errorMessage ? (
        <div
          role="alert"
          className="flex flex-col items-start justify-between gap-3 rounded-default border border-status-sla-breached bg-status-sla-breached-bg px-4 py-4 text-on-status-sla-breached-bg sm:flex-row sm:items-center"
        >
          <div className="flex items-center gap-2.5">
            <AlertCircle className="h-5 w-5 shrink-0" aria-hidden="true" />
            <p className="text-body-md">{errorMessage}</p>
          </div>
          <button
            type="button"
            onClick={() => void reloadTickets({ showSkeleton: true })}
            className="inline-flex shrink-0 items-center gap-1.5 rounded-sm border border-status-sla-breached bg-surface px-3 py-1.5 text-label-md text-on-status-sla-breached-bg transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
          >
            <RefreshCw className="h-3.5 w-3.5" aria-hidden="true" />
            <span>Reintentar</span>
          </button>
        </div>
      ) : null}

      {/* Contenedor principal del listado */}
      <section
        aria-label="Listado de tickets"
        className="overflow-hidden rounded-default border border-border-subtle bg-surface"
      >
        {isLoading ? (
          <div aria-busy="true" aria-label="Cargando tickets" className="p-4">
            <div className="flex flex-col gap-3">
              {Array.from({ length: 5 }).map((_, index) => (
                <div
                  key={index}
                  className="h-12 animate-pulse rounded-sm bg-surface-subtle"
                />
              ))}
            </div>
          </div>
        ) : items.length === 0 ? (
          <div className="px-6 py-12 text-center">
            <Inbox
              className="mx-auto mb-3 h-8 w-8 text-on-surface-muted"
              aria-hidden="true"
            />
            {hasActiveFilters ? (
              <>
                <p className="text-title-sm text-on-surface">
                  No se encontraron tickets con los filtros activos
                </p>
                <p className="mt-1 text-body-sm text-on-surface-muted">
                  Ajusta los criterios de búsqueda o limpia los filtros para ver más
                  resultados.
                </p>
                <div className="mt-4">
                  <button
                    type="button"
                    onClick={handleClearFilters}
                    className="inline-flex items-center gap-1.5 rounded-sm border border-border-subtle bg-surface px-4 py-2 text-label-lg text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
                  >
                    <FilterX className="h-4 w-4" aria-hidden="true" />
                    <span>Limpiar filtros</span>
                  </button>
                </div>
              </>
            ) : (
              <>
                <p className="text-title-sm text-on-surface">
                  {!isStaff
                    ? 'Aún no tienes tickets registrados'
                    : activeTab === 'assigned'
                      ? 'No tienes tickets asignados'
                      : activeTab === 'unassigned'
                        ? 'No hay tickets sin asignar en la cola general'
                        : 'No hay tickets registrados'}
                </p>
                <p className="mt-1 text-body-sm text-on-surface-muted">
                  {!isStaff
                    ? 'Crea una nueva solicitud de soporte para que el equipo pueda ayudarte.'
                    : activeTab === 'assigned'
                      ? 'Revisa la cola general para tomar solicitudes pendientes o crea un nuevo ticket.'
                      : 'Cuando ingresen nuevas incidencias aparecerán automáticamente aquí.'}
                </p>
                <div className="mt-4 flex flex-wrap items-center justify-center gap-2">
                  {isStaff && activeTab === 'assigned' ? (
                    <button
                      type="button"
                      onClick={() => handleTabChange('unassigned')}
                      className="inline-flex items-center gap-1.5 rounded-sm border border-border-subtle bg-surface px-4 py-2 text-label-lg text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
                    >
                      <span>Ver cola general</span>
                    </button>
                  ) : null}
                  <Link
                    to="/tickets/new"
                    state={{ from: currentLocationPath }}
                    className="inline-flex items-center gap-1.5 rounded-sm bg-primary px-4 py-2 text-label-lg text-on-primary transition-colors duration-150 ease-state-change hover:bg-primary-hover focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
                  >
                    <Plus className="h-4 w-4" aria-hidden="true" />
                    <span>Nuevo Ticket</span>
                  </Link>
                </div>
              </>
            )}
          </div>
        ) : (
          <>
            {/* Vista Escritorio (md+): Tabla de 8 columnas */}
            <div className="hidden overflow-x-auto md:block">
              <table className="w-full border-collapse text-left">
                <thead className="border-b border-border-subtle bg-surface-subtle">
                  <tr>
                    <th
                      scope="col"
                      className="whitespace-nowrap px-4 py-3 text-label-md uppercase text-on-surface-subtle"
                    >
                      Folio
                    </th>
                    <th
                      scope="col"
                      className="px-4 py-3 text-label-md uppercase text-on-surface-subtle"
                    >
                      Título
                    </th>
                    <th
                      scope="col"
                      className="whitespace-nowrap px-4 py-3 text-label-md uppercase text-on-surface-subtle"
                    >
                      Categoría
                    </th>
                    <th
                      scope="col"
                      className="whitespace-nowrap px-4 py-3 text-label-md uppercase text-on-surface-subtle"
                    >
                      Prioridad
                    </th>
                    <th
                      scope="col"
                      className="whitespace-nowrap px-4 py-3 text-label-md uppercase text-on-surface-subtle"
                    >
                      Estado
                    </th>
                    <th
                      scope="col"
                      className="whitespace-nowrap px-4 py-3 text-label-md uppercase text-on-surface-subtle"
                    >
                      SLA / Vencimiento
                    </th>
                    <th
                      scope="col"
                      className="whitespace-nowrap px-4 py-3 text-label-md uppercase text-on-surface-subtle"
                    >
                      Agente asignado
                    </th>
                    <th
                      scope="col"
                      className="whitespace-nowrap px-4 py-3 text-right text-label-md uppercase text-on-surface-subtle"
                    >
                      Acción
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-border-light">
                  {items.map((ticket) => {
                    const showQuickAssign =
                      user !== null &&
                      ticket.assignedAgentId === null &&
                      canAssignTicket(ticket.status, user.role);
                    const isAssigningThis = assigningTicketId === ticket.id;

                    return (
                      <tr
                        key={ticket.id}
                        onClick={() => handleOpenTicket(ticket.id)}
                        className="cursor-pointer transition-colors duration-150 ease-state-change hover:bg-surface-subtle"
                      >
                        <td className="whitespace-nowrap px-4 py-3">
                          <span className="font-mono text-mono-md tabular-nums text-primary">
                            {ticket.folio}
                          </span>
                        </td>
                        <td className="px-4 py-3">
                          <span className="line-clamp-2 text-body-md text-on-surface">
                            {ticket.title}
                          </span>
                        </td>
                        <td className="whitespace-nowrap px-4 py-3 text-body-sm text-on-surface-subtle">
                          {ticket.categoryName}
                        </td>
                        <td className="whitespace-nowrap px-4 py-3">
                          <TicketPriorityBadge priority={ticket.priority} />
                        </td>
                        <td className="whitespace-nowrap px-4 py-3">
                          <TicketStatusBadge status={ticket.status} />
                        </td>
                        <td className="whitespace-nowrap px-4 py-3">
                          <SlaStatusBadge
                            slaStatus={ticket.slaStatus}
                            label={formatSlaSummary(ticket)}
                          />
                        </td>
                        <td className="whitespace-nowrap px-4 py-3 text-body-sm">
                          {ticket.assignedAgentName ? (
                            <span className="text-on-surface">
                              {ticket.assignedAgentName}
                            </span>
                          ) : (
                            <span className="italic text-on-surface-muted">
                              Sin asignar
                            </span>
                          )}
                        </td>
                        <td className="whitespace-nowrap px-4 py-3 text-right">
                          <div className="inline-flex items-center justify-end gap-2">
                            {showQuickAssign ? (
                              <button
                                type="button"
                                disabled={isAssigningThis}
                                onClick={(event) =>
                                  void handleQuickSelfAssign(event, ticket)
                                }
                                className="inline-flex items-center gap-1 rounded-sm border border-border-subtle bg-surface px-2.5 py-1 text-label-md text-on-surface transition-colors duration-150 ease-state-change hover:bg-primary-soft hover:text-primary focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-60"
                              >
                                <UserCheck
                                  className="h-3.5 w-3.5"
                                  aria-hidden="true"
                                />
                                <span>
                                  {isAssigningThis ? 'Asignando...' : 'Asignarme'}
                                </span>
                              </button>
                            ) : null}

                            <Link
                              to={`/tickets/${ticket.id}`}
                              state={{ from: currentLocationPath }}
                              onClick={(event) => event.stopPropagation()}
                              className="inline-flex items-center rounded-sm px-2.5 py-1 text-label-lg text-primary transition-colors duration-150 ease-state-change hover:bg-primary-soft focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
                            >
                              Ver detalle
                            </Link>
                          </div>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>

            {/* Vista Móvil (< md): Tarjetas compactas apiladas */}
            <div className="divide-y divide-border-light md:hidden">
              {items.map((ticket) => {
                const showQuickAssign =
                  user !== null &&
                  ticket.assignedAgentId === null &&
                  canAssignTicket(ticket.status, user.role);
                const isAssigningThis = assigningTicketId === ticket.id;

                return (
                  <article
                    key={ticket.id}
                    onClick={() => handleOpenTicket(ticket.id)}
                    className="flex cursor-pointer flex-col gap-2.5 p-4 transition-colors duration-150 ease-state-change hover:bg-surface-subtle"
                  >
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <span className="font-mono text-mono-md tabular-nums text-primary">
                        {ticket.folio}
                      </span>
                      <div className="flex flex-wrap items-center gap-1.5">
                        <TicketPriorityBadge priority={ticket.priority} />
                        <TicketStatusBadge status={ticket.status} />
                      </div>
                    </div>

                    <p className="text-body-md text-on-surface">{ticket.title}</p>

                    <div className="flex flex-wrap items-center gap-2 text-body-sm text-on-surface-subtle">
                      <span>{ticket.categoryName}</span>
                      <span aria-hidden="true">·</span>
                      {ticket.assignedAgentName ? (
                        <span>{ticket.assignedAgentName}</span>
                      ) : (
                        <span className="italic text-on-surface-muted">
                          Sin asignar
                        </span>
                      )}
                    </div>

                    <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
                      <SlaStatusBadge
                        slaStatus={ticket.slaStatus}
                        label={formatSlaSummary(ticket)}
                      />

                      <div className="flex items-center gap-2">
                        {showQuickAssign ? (
                          <button
                            type="button"
                            disabled={isAssigningThis}
                            onClick={(event) =>
                              void handleQuickSelfAssign(event, ticket)
                            }
                            className="inline-flex items-center gap-1 rounded-sm border border-border-subtle bg-surface px-2.5 py-1 text-label-md text-on-surface transition-colors duration-150 ease-state-change hover:bg-primary-soft hover:text-primary focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-60"
                          >
                            <UserCheck className="h-3.5 w-3.5" aria-hidden="true" />
                            <span>
                              {isAssigningThis ? 'Asignando...' : 'Asignarme'}
                            </span>
                          </button>
                        ) : null}

                        <Link
                          to={`/tickets/${ticket.id}`}
                          state={{ from: currentLocationPath }}
                          onClick={(event) => event.stopPropagation()}
                          className="inline-flex items-center rounded-sm px-2.5 py-1 text-label-md text-primary transition-colors duration-150 ease-state-change hover:bg-primary-soft focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
                        >
                          Ver detalle
                        </Link>
                      </div>
                    </div>
                  </article>
                );
              })}
            </div>
          </>
        )}

        {/* Pie de paginación server-side */}
        <div className="flex flex-col gap-3 border-t border-border-light bg-surface px-4 py-3 sm:flex-row sm:items-center sm:justify-between">
          <span className="text-body-sm tabular-nums text-on-surface-subtle">
            {totalCount === 0
              ? 'Mostrando 0 de 0 tickets'
              : `Mostrando ${startItem}–${endItem} de ${totalCount} tickets`}
          </span>

          <div className="flex items-center gap-3">
            <span className="text-label-md tabular-nums text-on-surface-muted">
              Página {currentPage} de {Math.max(1, totalPages)}
            </span>

            <div className="flex items-center gap-2">
              <button
                type="button"
                disabled={currentPage <= 1 || isLoading}
                onClick={() =>
                  updateQueryParams({ page: String(Math.max(1, currentPage - 1)) })
                }
                className="inline-flex items-center gap-1 rounded-sm border border-border-subtle bg-surface px-3 py-1.5 text-label-md text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-50"
              >
                <ChevronLeft className="h-4 w-4" aria-hidden="true" />
                <span>Anterior</span>
              </button>

              <button
                type="button"
                disabled={totalPages === 0 || currentPage >= totalPages || isLoading}
                onClick={() =>
                  updateQueryParams({ page: String(currentPage + 1) })
                }
                className="inline-flex items-center gap-1 rounded-sm border border-border-subtle bg-surface px-3 py-1.5 text-label-md text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-50"
              >
                <span>Siguiente</span>
                <ChevronRight className="h-4 w-4" aria-hidden="true" />
              </button>
            </div>
          </div>
        </div>
      </section>
    </div>
  );
}
