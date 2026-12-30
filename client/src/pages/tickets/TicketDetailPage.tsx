import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import type { FormEvent } from 'react';
import {
  AlertCircle,
  ArrowLeft,
  Pencil,
  RefreshCw,
  ShieldAlert,
  X,
} from 'lucide-react';
import { Link, useLocation, useParams } from 'react-router-dom';
import { categoriesApi } from '../../api/categoriesApi';
import { extractApiError } from '../../api/problemDetails';
import { ticketsApi } from '../../api/ticketsApi';
import { TicketAttachmentsCard } from '../../components/tickets/TicketAttachmentsCard';
import {
  TicketPriorityBadge,
  TicketStatusBadge,
} from '../../components/tickets/TicketBadges';
import { TicketConversationCard } from '../../components/tickets/TicketConversationCard';
import {
  TicketHistoryCard,
  TicketManagementCard,
  TicketSlaCard,
} from '../../components/tickets/TicketSidebarCards';
import { useAuth } from '../../context/useAuth';
import { useSignalR } from '../../context/useSignalR';
import { useTicketSubscription } from '../../hooks/useTicketSubscription';
import type {
  AssignableAgentDto,
  CategoryDto,
  TicketAttachmentDto,
  TicketCommentDto,
  TicketDetailDto,
  TicketHistoryDto,
  TicketPriority,
  TicketStatus,
} from '../../types/tickets';
import {
  formatTicketPriority,
  formatUtcDateTime,
} from '../../utils/ticketFormatting';
import { canEditTicket } from '../../utils/ticketStateMachine';

const MAX_TITLE_LENGTH = 200;
const MAX_DESCRIPTION_LENGTH = 4000;

const PRIORITY_OPTIONS: readonly TicketPriority[] = [
  'Baja',
  'Media',
  'Alta',
  'Critica',
];

interface LoadedTicketBundle {
  loadedTicketId: string | null;
  ticket: TicketDetailDto | null;
  comments: TicketCommentDto[];
  attachments: TicketAttachmentDto[];
  history: TicketHistoryDto[];
  categories: CategoryDto[];
  assignableAgents: AssignableAgentDto[];
  errorStatus: number | null;
  errorMessage: string | null;
  manualLoading: boolean;
}

interface EditDraftState {
  title: string;
  description: string;
  categoryId: string;
  priority: TicketPriority;
}

function appendUniqueById<T extends { id: string }>(
  list: readonly T[],
  item: T,
): T[] {
  if (list.some((existing) => existing.id === item.id)) {
    return list as T[];
  }
  return [...list, item];
}

export function TicketDetailPage() {
  const { id } = useParams<{ id: string }>();
  const ticketId = id?.trim() ?? '';
  const location = useLocation();
  const { user } = useAuth();
  const { subscribe } = useSignalR();

  const isStaff = user?.role === 'Agente' || user?.role === 'Administrador';
  const returnTo =
    (location.state as { from?: string } | null)?.from || '/tickets';

  // Suscripción al grupo SignalR del ticket (JoinTicketGroup / LeaveTicketGroup)
  useTicketSubscription(ticketId || null);

  const [bundle, setBundle] = useState<LoadedTicketBundle>({
    loadedTicketId: null,
    ticket: null,
    comments: [],
    attachments: [],
    history: [],
    categories: [],
    assignableAgents: [],
    errorStatus: null,
    errorMessage: null,
    manualLoading: false,
  });

  const [isEditing, setIsEditing] = useState(false);
  const [editDraft, setEditDraft] = useState<EditDraftState>({
    title: '',
    description: '',
    categoryId: '',
    priority: 'Media',
  });
  const [editError, setEditError] = useState<string | null>(null);
  const [isSavingEdit, setIsSavingEdit] = useState(false);

  const [isMutating, setIsMutating] = useState(false);
  const [mutationError, setMutationError] = useState<string | null>(null);
  const [conflictBannerMessage, setConflictBannerMessage] = useState<
    string | null
  >(null);

  const requestCounterRef = useRef(0);
  const isEditingDirtyRef = useRef(false);
  const ticketRef = useRef<TicketDetailDto | null>(null);

  const isLoading =
    bundle.manualLoading ||
    (ticketId.length > 0 && bundle.loadedTicketId !== ticketId);
  const ticket = bundle.loadedTicketId === ticketId ? bundle.ticket : null;
  const comments = useMemo(
    () => (bundle.loadedTicketId === ticketId ? bundle.comments : []),
    [bundle.loadedTicketId, bundle.comments, ticketId],
  );
  const attachments = useMemo(
    () => (bundle.loadedTicketId === ticketId ? bundle.attachments : []),
    [bundle.loadedTicketId, bundle.attachments, ticketId],
  );
  const history = useMemo(
    () => (bundle.loadedTicketId === ticketId ? bundle.history : []),
    [bundle.loadedTicketId, bundle.history, ticketId],
  );
  const categories = bundle.categories;
  const assignableAgents = bundle.assignableAgents;
  const errorStatus =
    bundle.loadedTicketId === ticketId ? bundle.errorStatus : null;
  const errorMessage =
    bundle.loadedTicketId === ticketId ? bundle.errorMessage : null;

  const hasUnsavedEditChanges = Boolean(
    isEditing &&
      ticket &&
      (editDraft.title !== ticket.title ||
        editDraft.description !== ticket.description ||
        editDraft.categoryId !== String(ticket.categoryId) ||
        editDraft.priority !== ticket.priority),
  );

  useEffect(() => {
    isEditingDirtyRef.current = hasUnsavedEditChanges;
  }, [hasUnsavedEditChanges]);

  useEffect(() => {
    ticketRef.current = ticket;
  }, [ticket]);

  const fetchAllData = useCallback(
    async (options: {
      showSkeleton?: boolean;
      preserveTicketWhenEditing?: boolean;
    } = {}) => {
      if (!ticketId) {
        return;
      }

      const requestId = ++requestCounterRef.current;

      if (options.showSkeleton) {
        setBundle((prev) => ({
          ...prev,
          manualLoading: true,
          errorStatus: null,
          errorMessage: null,
        }));
      }

      try {
        const [
          ticketData,
          commentsData,
          attachmentsData,
          historyData,
          categoriesData,
          agentsData,
        ] = await Promise.all([
          ticketsApi.getTicketById(ticketId),
          ticketsApi.getTicketComments(ticketId),
          ticketsApi.getTicketAttachments(ticketId),
          ticketsApi.getTicketHistory(ticketId),
          categoriesApi.getCategories(false).catch(() => [] as CategoryDto[]),
          isStaff
            ? ticketsApi
                .getAssignableAgents()
                .catch(() => [] as AssignableAgentDto[])
            : Promise.resolve([] as AssignableAgentDto[]),
        ]);

        if (requestId !== requestCounterRef.current) {
          return;
        }

        setBundle((prev) => ({
          loadedTicketId: ticketId,
          ticket:
            options.preserveTicketWhenEditing &&
            isEditingDirtyRef.current &&
            prev.ticket
              ? prev.ticket
              : ticketData,
          comments: commentsData,
          attachments: attachmentsData,
          history: historyData,
          categories:
            categoriesData.length > 0 ? categoriesData : prev.categories,
          assignableAgents:
            isStaff && agentsData.length > 0 ? agentsData : prev.assignableAgents,
          errorStatus: null,
          errorMessage: null,
          manualLoading: false,
        }));
      } catch (error) {
        if (requestId !== requestCounterRef.current) {
          return;
        }

        const apiError = extractApiError(error);
        setBundle((prev) => ({
          ...prev,
          loadedTicketId: ticketId,
          ticket: null,
          errorStatus: apiError.status,
          errorMessage: apiError.message,
          manualLoading: false,
        }));
      }
    },
    [ticketId, isStaff],
  );

  // Carga inicial en paralelo sin llamadas síncronas a setState en el cuerpo del efecto
  useEffect(() => {
    if (!ticketId) {
      return;
    }

    const requestId = ++requestCounterRef.current;

    void Promise.all([
      ticketsApi.getTicketById(ticketId),
      ticketsApi.getTicketComments(ticketId),
      ticketsApi.getTicketAttachments(ticketId),
      ticketsApi.getTicketHistory(ticketId),
      categoriesApi.getCategories(false).catch(() => [] as CategoryDto[]),
      isStaff
        ? ticketsApi
            .getAssignableAgents()
            .catch(() => [] as AssignableAgentDto[])
        : Promise.resolve([] as AssignableAgentDto[]),
    ])
      .then(
        ([
          ticketData,
          commentsData,
          attachmentsData,
          historyData,
          categoriesData,
          agentsData,
        ]) => {
          if (requestId !== requestCounterRef.current) {
            return;
          }

          setBundle({
            loadedTicketId: ticketId,
            ticket: ticketData,
            comments: commentsData,
            attachments: attachmentsData,
            history: historyData,
            categories: categoriesData,
            assignableAgents: agentsData,
            errorStatus: null,
            errorMessage: null,
            manualLoading: false,
          });
        },
      )
      .catch((error: unknown) => {
        if (requestId !== requestCounterRef.current) {
          return;
        }

        const apiError = extractApiError(error);
        setBundle((prev) => ({
          ...prev,
          loadedTicketId: ticketId,
          ticket: null,
          errorStatus: apiError.status,
          errorMessage: apiError.message,
          manualLoading: false,
        }));
      });
  }, [ticketId, isStaff]);

  const refreshHistorySilently = useCallback(async () => {
    if (!ticketId) {
      return;
    }

    try {
      const latestHistory = await ticketsApi.getTicketHistory(ticketId);
      setBundle((prev) =>
        prev.loadedTicketId === ticketId
          ? { ...prev, history: latestHistory }
          : prev,
      );
    } catch {
      // Mantener historial previo si falla la actualización silenciosa.
    }
  }, [ticketId]);

  // Integración en vivo con SignalR filtrada por ticketId
  useEffect(() => {
    if (!ticketId) {
      return;
    }

    const handleTicketMutationEvent = (updatedTicket: TicketDetailDto) => {
      if (updatedTicket.id !== ticketId) {
        return;
      }

      if (isEditingDirtyRef.current) {
        setConflictBannerMessage(
          'Otro usuario actualizó este ticket mientras editabas. Recarga para ver los últimos cambios.',
        );
        return;
      }

      setBundle((prev) =>
        prev.loadedTicketId === ticketId
          ? { ...prev, ticket: updatedTicket }
          : prev,
      );
      void refreshHistorySilently();
    };

    const unsubscribers = [
      subscribe('TicketUpdated', (event) => {
        handleTicketMutationEvent(event.ticket);
      }),
      subscribe('TicketAssigned', (event) => {
        handleTicketMutationEvent(event.ticket);
      }),
      subscribe('TicketStatusChanged', (event) => {
        handleTicketMutationEvent(event.ticket);
      }),
      subscribe('TicketCommentAdded', (event) => {
        if (event.ticketId !== ticketId) {
          return;
        }

        if (user?.role === 'Solicitante' && event.comment.isInternalNote) {
          return;
        }

        setBundle((prev) =>
          prev.loadedTicketId === ticketId
            ? {
                ...prev,
                comments: appendUniqueById(prev.comments, event.comment),
              }
            : prev,
        );

        const currentTicket = ticketRef.current;
        if (
          currentTicket &&
          !isEditingDirtyRef.current &&
          !event.comment.isInternalNote &&
          event.comment.authorId !== currentTicket.requesterId &&
          currentTicket.firstResponseAtUtc === null
        ) {
          void ticketsApi
            .getTicketById(ticketId)
            .then((refreshed) => {
              setBundle((prev) =>
                prev.loadedTicketId === ticketId
                  ? { ...prev, ticket: refreshed }
                  : prev,
              );
            })
            .catch(() => {
              // Ignorar fallo silencioso de metadatos.
            });
        }
      }),
      subscribe('TicketAttachmentUploaded', (event) => {
        if (event.ticketId !== ticketId) {
          return;
        }

        setBundle((prev) =>
          prev.loadedTicketId === ticketId
            ? {
                ...prev,
                attachments: appendUniqueById(prev.attachments, event.attachment),
              }
            : prev,
        );
      }),
      subscribe('SlaAlertTriggered', (event) => {
        if (event.ticketId !== ticketId) {
          return;
        }

        setBundle((prev) => {
          if (prev.loadedTicketId !== ticketId || !prev.ticket) {
            return prev;
          }

          const isBreached = event.alertType === 'Breached';
          return {
            ...prev,
            ticket: {
              ...prev.ticket,
              slaStatus: isBreached ? 'Breached' : 'Warning',
              isSlaBreached: isBreached ? true : prev.ticket.isSlaBreached,
              slaBreachedAtUtc: isBreached
                ? (prev.ticket.slaBreachedAtUtc ?? event.occurredAtUtc)
                : prev.ticket.slaBreachedAtUtc,
              slaWarningSentAtUtc: !isBreached
                ? (prev.ticket.slaWarningSentAtUtc ?? event.occurredAtUtc)
                : prev.ticket.slaWarningSentAtUtc,
            },
          };
        });
      }),
      subscribe('reconnected', () => {
        void fetchAllData({
          showSkeleton: false,
          preserveTicketWhenEditing: true,
        });
      }),
    ];

    return () => {
      for (const unsubscribe of unsubscribers) {
        unsubscribe();
      }
    };
  }, [ticketId, user?.role, subscribe, refreshHistorySilently, fetchAllData]);

  function handleOpenEdit() {
    if (!ticket) {
      return;
    }

    setEditDraft({
      title: ticket.title,
      description: ticket.description,
      categoryId: String(ticket.categoryId),
      priority: ticket.priority,
    });
    setEditError(null);
    setIsEditing(true);
  }

  function handleCancelEdit() {
    setIsEditing(false);
    setEditError(null);
  }

  async function handleSaveEdit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();

    if (!ticket || isSavingEdit) {
      return;
    }

    const trimmedTitle = editDraft.title.trim();
    const trimmedDescription = editDraft.description.trim();
    const parsedCategoryId = Number.parseInt(editDraft.categoryId, 10);

    if (!trimmedTitle) {
      setEditError('El título del ticket es obligatorio.');
      return;
    }

    if (!trimmedDescription) {
      setEditError('La descripción del ticket es obligatoria.');
      return;
    }

    if (!Number.isFinite(parsedCategoryId) || parsedCategoryId <= 0) {
      setEditError('Selecciona una categoría válida.');
      return;
    }

    setEditError(null);
    setMutationError(null);
    setIsSavingEdit(true);

    try {
      const updated = await ticketsApi.updateTicket(ticket.id, {
        title: trimmedTitle,
        description: trimmedDescription,
        categoryId: parsedCategoryId,
        priority: editDraft.priority,
        rowVersion: ticket.rowVersion,
      });

      setBundle((prev) =>
        prev.loadedTicketId === ticketId ? { ...prev, ticket: updated } : prev,
      );
      setIsEditing(false);
      setConflictBannerMessage(null);
      await refreshHistorySilently();
    } catch (error) {
      const apiError = extractApiError(error);
      if (apiError.status === 409) {
        setConflictBannerMessage(
          'Otro agente actualizó este ticket. Recarga para ver los últimos cambios.',
        );
      } else {
        setEditError(apiError.message);
      }
    } finally {
      setIsSavingEdit(false);
    }
  }

  async function handleAssignAgent(agentId: string) {
    if (!ticket || isMutating) {
      return;
    }

    setMutationError(null);
    setIsMutating(true);

    try {
      const updated = await ticketsApi.assignTicket(ticket.id, {
        agentId,
        rowVersion: ticket.rowVersion,
      });

      setBundle((prev) =>
        prev.loadedTicketId === ticketId ? { ...prev, ticket: updated } : prev,
      );
      setConflictBannerMessage(null);
      await refreshHistorySilently();
    } catch (error) {
      const apiError = extractApiError(error);
      if (apiError.status === 409) {
        setConflictBannerMessage(
          'Otro agente actualizó este ticket. Recarga para ver los últimos cambios.',
        );
      } else {
        setMutationError(apiError.message);
      }
    } finally {
      setIsMutating(false);
    }
  }

  async function handleChangeStatus(targetStatus: TicketStatus) {
    if (!ticket || isMutating) {
      return;
    }

    setMutationError(null);
    setIsMutating(true);

    try {
      const updated = await ticketsApi.changeTicketStatus(ticket.id, {
        targetStatus,
        rowVersion: ticket.rowVersion,
      });

      setBundle((prev) =>
        prev.loadedTicketId === ticketId ? { ...prev, ticket: updated } : prev,
      );
      setConflictBannerMessage(null);
      await refreshHistorySilently();
    } catch (error) {
      const apiError = extractApiError(error);
      if (apiError.status === 409) {
        setConflictBannerMessage(
          'Otro agente actualizó este ticket. Recarga para ver los últimos cambios.',
        );
      } else {
        setMutationError(apiError.message);
      }
    } finally {
      setIsMutating(false);
    }
  }

  async function handleReloadAfterConflict() {
    setConflictBannerMessage(null);
    setMutationError(null);
    setEditError(null);
    setIsEditing(false);
    await fetchAllData({
      showSkeleton: false,
      preserveTicketWhenEditing: false,
    });
  }

  function handleCommentCreated(created: TicketCommentDto) {
    setBundle((prev) =>
      prev.loadedTicketId === ticketId
        ? { ...prev, comments: appendUniqueById(prev.comments, created) }
        : prev,
    );

    if (
      ticket &&
      !created.isInternalNote &&
      created.authorId !== ticket.requesterId &&
      ticket.firstResponseAtUtc === null
    ) {
      void ticketsApi
        .getTicketById(ticket.id)
        .then((refreshed) => {
          setBundle((prev) =>
            prev.loadedTicketId === ticketId
              ? { ...prev, ticket: refreshed }
              : prev,
          );
        })
        .catch(() => {
          // Ignorar fallo silencioso.
        });
    }
  }

  function handleAttachmentUploaded(created: TicketAttachmentDto) {
    setBundle((prev) =>
      prev.loadedTicketId === ticketId
        ? {
            ...prev,
            attachments: appendUniqueById(prev.attachments, created),
          }
        : prev,
    );
  }

  if (!user) {
    return null;
  }

  // Pantalla de carga (skeleton limpio)
  if (isLoading) {
    return (
      <div
        aria-busy="true"
        aria-label="Cargando detalle del ticket"
        className="flex flex-col gap-5"
      >
        <div className="h-5 w-48 animate-pulse rounded-sm bg-border-light" />
        <div className="h-8 w-3/4 animate-pulse rounded-sm bg-border-light" />
        <div className="grid grid-cols-1 gap-6 xl:grid-cols-12">
          <div className="flex flex-col gap-5 xl:col-span-8">
            <div className="h-44 animate-pulse rounded-default border border-border-light bg-surface" />
            <div className="h-36 animate-pulse rounded-default border border-border-light bg-surface" />
            <div className="h-64 animate-pulse rounded-default border border-border-light bg-surface" />
          </div>
          <div className="flex flex-col gap-5 xl:col-span-4">
            <div className="h-52 animate-pulse rounded-default border border-border-light bg-surface" />
            <div className="h-48 animate-pulse rounded-default border border-border-light bg-surface" />
          </div>
        </div>
      </div>
    );
  }

  // Pantallas claras para 404, 403 y error de red
  if (!ticket) {
    const isNotFound = errorStatus === 404 || !ticketId;
    const isForbidden = errorStatus === 403;

    return (
      <div className="mx-auto flex w-full max-w-xl flex-col items-center gap-4 rounded-default border border-border-subtle bg-surface p-8 text-center">
        {isForbidden ? (
          <ShieldAlert
            className="h-10 w-10 text-status-sla-breached"
            aria-hidden="true"
          />
        ) : (
          <AlertCircle
            className="h-10 w-10 text-status-sla-breached"
            aria-hidden="true"
          />
        )}

        <h1 className="text-headline-md text-on-surface">
          {isNotFound
            ? 'Ticket no encontrado'
            : isForbidden
              ? 'Sin permiso para ver este ticket'
              : 'No se pudo cargar el ticket'}
        </h1>

        <p className="text-body-md text-on-surface-subtle">
          {isNotFound
            ? 'El ticket solicitado no existe o el identificador proporcionado no es válido.'
            : isForbidden
              ? 'No cuentas con permisos para consultar este ticket.'
              : errorMessage ?? 'Ocurrió un error al consultar el ticket.'}
        </p>

        <div className="flex flex-wrap items-center justify-center gap-3 pt-1">
          {!isNotFound && !isForbidden ? (
            <button
              type="button"
              onClick={() => void fetchAllData({ showSkeleton: true })}
              className="inline-flex items-center gap-1.5 rounded-sm bg-primary px-4 py-2 text-label-lg text-on-primary transition-colors duration-150 ease-state-change hover:bg-primary-hover focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
            >
              <RefreshCw className="h-4 w-4" aria-hidden="true" />
              <span>Reintentar</span>
            </button>
          ) : null}

          <Link
            to={returnTo}
            className="inline-flex items-center gap-1.5 rounded-sm border border-border-subtle bg-surface px-4 py-2 text-label-lg text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
          >
            <ArrowLeft className="h-4 w-4" aria-hidden="true" />
            <span>Volver a Bandeja de Tickets</span>
          </Link>
        </div>
      </div>
    );
  }

  const isOwner = ticket.requesterId === user.id;
  const allowEdit = canEditTicket(ticket.status, user.role, isOwner);

  return (
    <div className="flex flex-col gap-5">
      {/* Cabecera del ticket */}
      <div className="flex flex-col gap-3">
        <Link
          to={returnTo}
          className="inline-flex items-center gap-1.5 self-start rounded-sm text-label-md text-primary transition-colors duration-150 ease-state-change hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
        >
          <ArrowLeft className="h-4 w-4" aria-hidden="true" />
          <span>Volver a Bandeja de Tickets</span>
        </Link>

        <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
          <div className="flex min-w-0 flex-col gap-2">
            <div className="flex flex-wrap items-center gap-2">
              <span className="rounded-sm border border-border-subtle bg-surface px-2.5 py-0.5 font-mono text-mono-md tabular-nums text-primary">
                {ticket.folio}
              </span>
              <TicketStatusBadge status={ticket.status} />
              <TicketPriorityBadge priority={ticket.priority} />
            </div>

            <h1 className="text-headline-lg-mobile text-on-surface lg:text-headline-lg">
              {ticket.title}
            </h1>
          </div>

          {allowEdit && !isEditing ? (
            <button
              type="button"
              onClick={handleOpenEdit}
              className="inline-flex shrink-0 items-center gap-1.5 self-start rounded-sm border border-border-subtle bg-surface px-3.5 py-2 text-label-lg text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary sm:self-auto"
            >
              <Pencil
                className="h-4 w-4 text-on-surface-subtle"
                aria-hidden="true"
              />
              <span>Editar ticket</span>
            </button>
          ) : null}
        </div>
      </div>

      {/* Banner ámbar de conflicto optimista HTTP 409 (oculto por defecto) */}
      {conflictBannerMessage ? (
        <div
          role="alert"
          aria-label="Conflicto de concurrencia"
          className="flex flex-col gap-3 rounded-sm border border-accent bg-accent-bg px-4 py-3 text-on-accent-bg sm:flex-row sm:items-center sm:justify-between"
        >
          <div className="flex items-center gap-2">
            <AlertCircle className="h-4 w-4 shrink-0" aria-hidden="true" />
            <span className="text-body-sm">{conflictBannerMessage}</span>
          </div>
          <button
            type="button"
            onClick={() => void handleReloadAfterConflict()}
            className="inline-flex shrink-0 items-center gap-1.5 self-start rounded-sm bg-accent px-3 py-1.5 text-label-md text-on-accent transition-opacity duration-150 hover:opacity-90 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary sm:self-auto"
          >
            <RefreshCw className="h-3.5 w-3.5" aria-hidden="true" />
            <span>Recargar</span>
          </button>
        </div>
      ) : null}

      {/* Error operativo de mutación */}
      {mutationError ? (
        <div
          role="alert"
          className="flex items-center justify-between gap-3 rounded-sm border border-status-sla-breached bg-status-sla-breached-bg px-4 py-3 text-body-sm text-on-status-sla-breached-bg"
        >
          <div className="flex items-center gap-2">
            <AlertCircle className="h-4 w-4 shrink-0" aria-hidden="true" />
            <span>{mutationError}</span>
          </div>
          <button
            type="button"
            onClick={() => setMutationError(null)}
            aria-label="Cerrar aviso de error"
            className="rounded-sm p-1 hover:bg-surface/40"
          >
            <X className="h-4 w-4" aria-hidden="true" />
          </button>
        </div>
      ) : null}

      {/* Formulario inline de edición (PUT /api/tickets/{id}) */}
      {isEditing ? (
        <form
          onSubmit={(event) => void handleSaveEdit(event)}
          noValidate
          aria-label="Editar ticket"
          className="flex flex-col gap-4 rounded-default border border-primary bg-surface p-5 sm:p-6"
        >
          <div className="flex items-center justify-between border-b border-border-light pb-3">
            <h2 className="text-headline-md text-on-surface">Editar ticket</h2>
            <button
              type="button"
              disabled={isSavingEdit}
              onClick={handleCancelEdit}
              className="rounded-sm px-2 py-1 text-label-md text-on-surface-subtle hover:bg-surface-subtle"
            >
              Cancelar
            </button>
          </div>

          {editError ? (
            <div
              role="alert"
              className="flex items-center gap-2 rounded-sm border border-status-sla-breached bg-status-sla-breached-bg px-3 py-2 text-body-sm text-on-status-sla-breached-bg"
            >
              <AlertCircle className="h-4 w-4 shrink-0" aria-hidden="true" />
              <span>{editError}</span>
            </div>
          ) : null}

          <div className="flex flex-col gap-1.5">
            <div className="flex items-center justify-between">
              <label
                htmlFor="edit-ticket-title"
                className="text-label-md text-on-surface-subtle"
              >
                Título
              </label>
              <span className="font-mono text-mono-sm tabular-nums text-on-surface-muted">
                {editDraft.title.length} / {MAX_TITLE_LENGTH}
              </span>
            </div>
            <input
              id="edit-ticket-title"
              type="text"
              maxLength={MAX_TITLE_LENGTH}
              disabled={isSavingEdit}
              value={editDraft.title}
              onChange={(event) =>
                setEditDraft((prev) => ({ ...prev, title: event.target.value }))
              }
              className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary"
            />
          </div>

          <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
            <div className="flex flex-col gap-1.5">
              <label
                htmlFor="edit-ticket-category"
                className="text-label-md text-on-surface-subtle"
              >
                Categoría
              </label>
              <select
                id="edit-ticket-category"
                disabled={isSavingEdit}
                value={editDraft.categoryId}
                onChange={(event) =>
                  setEditDraft((prev) => ({
                    ...prev,
                    categoryId: event.target.value,
                  }))
                }
                className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary"
              >
                {categories.map((category) => (
                  <option key={category.id} value={String(category.id)}>
                    {category.name}
                  </option>
                ))}
              </select>
            </div>

            <div className="flex flex-col gap-1.5">
              <label
                htmlFor="edit-ticket-priority"
                className="text-label-md text-on-surface-subtle"
              >
                Prioridad
              </label>
              <select
                id="edit-ticket-priority"
                disabled={isSavingEdit}
                value={editDraft.priority}
                onChange={(event) =>
                  setEditDraft((prev) => ({
                    ...prev,
                    priority: event.target.value as TicketPriority,
                  }))
                }
                className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary"
              >
                {PRIORITY_OPTIONS.map((option) => (
                  <option key={option} value={option}>
                    {formatTicketPriority(option)}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="flex flex-col gap-1.5">
            <div className="flex items-center justify-between">
              <label
                htmlFor="edit-ticket-description"
                className="text-label-md text-on-surface-subtle"
              >
                Descripción
              </label>
              <span className="font-mono text-mono-sm tabular-nums text-on-surface-muted">
                {editDraft.description.length} / {MAX_DESCRIPTION_LENGTH}
              </span>
            </div>
            <textarea
              id="edit-ticket-description"
              rows={5}
              maxLength={MAX_DESCRIPTION_LENGTH}
              disabled={isSavingEdit}
              value={editDraft.description}
              onChange={(event) =>
                setEditDraft((prev) => ({
                  ...prev,
                  description: event.target.value,
                }))
              }
              className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary"
            />
          </div>

          <div className="flex justify-end gap-2 border-t border-border-light pt-3">
            <button
              type="button"
              disabled={isSavingEdit}
              onClick={handleCancelEdit}
              className="rounded-sm border border-border-subtle bg-surface px-4 py-2 text-label-lg text-on-surface hover:bg-surface-subtle"
            >
              Cancelar
            </button>
            <button
              type="submit"
              disabled={isSavingEdit}
              className="rounded-sm bg-primary px-4 py-2 text-label-lg text-on-primary hover:bg-primary-hover disabled:opacity-60"
            >
              {isSavingEdit ? 'Guardando...' : 'Guardar cambios'}
            </button>
          </div>
        </form>
      ) : null}

      {/* Grid responsivo de 12 columnas: en móvil Gestión (order-1) encima del contenido principal (order-2) y SLA/Bitácora (order-3); en xl+ 8 izq / 4 der */}
      <div className="grid grid-cols-1 gap-6 xl:grid-cols-12 xl:grid-rows-[auto_1fr] xl:items-start">
        {/* Tarjeta Gestión: arriba en móvil, columna derecha fila 1 en xl+ */}
        <div className="order-1 xl:order-2 xl:col-span-4 xl:col-start-9 xl:row-start-1">
          <TicketManagementCard
            ticket={ticket}
            userId={user.id}
            userRole={user.role}
            isOwner={isOwner}
            assignableAgents={assignableAgents}
            isMutating={isMutating}
            onAssignAgent={(agentId) => void handleAssignAgent(agentId)}
            onChangeStatus={(targetStatus) =>
              void handleChangeStatus(targetStatus)
            }
          />
        </div>

        {/* Columna izquierda principal (8 cols en xl+): Descripción, Adjuntos y Conversación */}
        <div className="order-2 flex flex-col gap-6 xl:order-1 xl:col-span-8 xl:row-span-2">
          {/* Descripción inicial */}
          <section
            aria-labelledby="ticket-description-heading"
            className="flex flex-col gap-3 rounded-default border border-border-subtle bg-surface p-5 sm:p-6"
          >
            <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border-light pb-3">
              <h2
                id="ticket-description-heading"
                className="text-headline-md text-on-surface"
              >
                Descripción inicial
              </h2>
              <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-body-sm text-on-surface-muted">
                <span>
                  Solicitante:{' '}
                  <strong className="font-medium text-on-surface">
                    {ticket.requesterName}
                  </strong>
                </span>
                <span>
                  Categoría:{' '}
                  <strong className="font-medium text-on-surface">
                    {ticket.categoryName}
                  </strong>
                </span>
                <span className="font-mono text-mono-sm tabular-nums">
                  {formatUtcDateTime(ticket.createdAtUtc)}
                </span>
              </div>
            </div>

            <p className="whitespace-pre-wrap text-body-md text-on-surface">
              {ticket.description}
            </p>
          </section>

          {/* Archivos adjuntos */}
          <TicketAttachmentsCard
            ticketId={ticket.id}
            ticketStatus={ticket.status}
            attachments={attachments}
            onAttachmentUploaded={handleAttachmentUploaded}
          />

          {/* Conversación y Notas */}
          <TicketConversationCard
            ticketId={ticket.id}
            ticketStatus={ticket.status}
            requesterId={ticket.requesterId}
            userRole={user.role}
            comments={comments}
            onCommentCreated={handleCommentCreated}
          />
        </div>

        {/* Columna derecha inferior (SLA + Bitácora) */}
        <div className="order-3 flex flex-col gap-6 xl:order-3 xl:col-span-4 xl:col-start-9 xl:row-start-2">
          <TicketSlaCard ticket={ticket} />
          <TicketHistoryCard
            ticket={ticket}
            history={history}
            categories={categories}
            assignableAgents={assignableAgents}
          />
        </div>
      </div>
    </div>
  );
}
