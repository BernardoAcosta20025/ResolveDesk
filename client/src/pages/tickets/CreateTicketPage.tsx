import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import type { ChangeEvent, DragEvent, FormEvent } from 'react';
import {
  AlertCircle,
  ArrowLeft,
  CheckCircle2,
  Clock,
  CloudUpload,
  FileText,
  RefreshCw,
  Trash2,
} from 'lucide-react';
import { useLocation, useNavigate } from 'react-router-dom';
import { categoriesApi } from '../../api/categoriesApi';
import { extractApiError } from '../../api/problemDetails';
import { slaPoliciesApi } from '../../api/slaPoliciesApi';
import { ticketsApi } from '../../api/ticketsApi';
import type {
  CategoryDto,
  SlaPolicyDto,
  TicketDetailDto,
  TicketPriority,
} from '../../types/tickets';
import {
  ALLOWED_ATTACHMENT_ACCEPT,
  ALLOWED_ATTACHMENT_FORMATS_TEXT,
  validateAttachmentFile,
} from '../../utils/attachmentValidation';
import {
  formatFileSize,
  formatSlaPolicyDuration,
  formatTicketPriority,
} from '../../utils/ticketFormatting';

const MAX_TITLE_LENGTH = 200;
const MAX_DESCRIPTION_LENGTH = 4000;

const PRIORITY_OPTIONS: readonly TicketPriority[] = [
  'Baja',
  'Media',
  'Alta',
  'Critica',
];

type PendingAttachmentStatus = 'pending' | 'uploading' | 'uploaded' | 'failed';

interface PendingAttachmentItem {
  id: string;
  file: File;
  status: PendingAttachmentStatus;
  errorMessage?: string;
}

interface FieldErrorsState {
  title?: string;
  categoryId?: string;
  priority?: string;
  description?: string;
}

function createClientFileId(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return `file-${Date.now()}-${Math.random().toString(36).slice(2, 9)}`;
}

export function CreateTicketPage() {
  const location = useLocation();
  const navigate = useNavigate();

  const returnTo =
    (location.state as { from?: string } | null)?.from || '/tickets';

  const [title, setTitle] = useState('');
  const [categoryId, setCategoryId] = useState('');
  const [priority, setPriority] = useState<TicketPriority>('Media');
  const [description, setDescription] = useState('');

  const [categories, setCategories] = useState<CategoryDto[]>([]);
  const [isLoadingCategories, setIsLoadingCategories] = useState(true);
  const [categoriesError, setCategoriesError] = useState<string | null>(null);

  const [slaPolicies, setSlaPolicies] = useState<SlaPolicyDto[]>([]);
  const [isLoadingSla, setIsLoadingSla] = useState(true);

  const [pendingAttachments, setPendingAttachments] = useState<
    PendingAttachmentItem[]
  >([]);
  const [rejectedFileErrors, setRejectedFileErrors] = useState<string[]>([]);
  const [isDragActive, setIsDragActive] = useState(false);

  const [fieldErrors, setFieldErrors] = useState<FieldErrorsState>({});
  const [submitError, setSubmitError] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [uploadProgressText, setUploadProgressText] = useState<string | null>(
    null,
  );
  const [createdTicket, setCreatedTicket] = useState<TicketDetailDto | null>(
    null,
  );
  const [showDiscardConfirm, setShowDiscardConfirm] = useState(false);

  const fileInputRef = useRef<HTMLInputElement | null>(null);

  const loadCategories = useCallback(async () => {
    setIsLoadingCategories(true);
    setCategoriesError(null);

    try {
      const data = await categoriesApi.getCategories(false);
      setCategories(data.filter((item) => item.isActive));
    } catch (error) {
      const apiError = extractApiError(error);
      setCategoriesError(apiError.message);
    } finally {
      setIsLoadingCategories(false);
    }
  }, []);

  useEffect(() => {
    let isActive = true;

    void categoriesApi
      .getCategories(false)
      .then((data) => {
        if (isActive) {
          setCategories(data.filter((item) => item.isActive));
          setCategoriesError(null);
        }
      })
      .catch((error: unknown) => {
        if (isActive) {
          const apiError = extractApiError(error);
          setCategoriesError(apiError.message);
        }
      })
      .finally(() => {
        if (isActive) {
          setIsLoadingCategories(false);
        }
      });

    void slaPoliciesApi
      .getSlaPolicies()
      .then((policies) => {
        if (isActive) {
          setSlaPolicies(policies);
        }
      })
      .catch(() => {
        // Si falla la carga auxiliar de SLA, el formulario sigue siendo utilizable.
      })
      .finally(() => {
        if (isActive) {
          setIsLoadingSla(false);
        }
      });

    return () => {
      isActive = false;
    };
  }, []);

  const selectedSlaPolicy = useMemo(
    () =>
      slaPolicies.find(
        (policy) => policy.isActive && policy.priority === priority,
      ) ?? null,
    [slaPolicies, priority],
  );

  const failedAttachments = useMemo(
    () => pendingAttachments.filter((item) => item.status === 'failed'),
    [pendingAttachments],
  );

  const isDirty =
    createdTicket === null &&
    (title.trim().length > 0 ||
      description.trim().length > 0 ||
      pendingAttachments.length > 0);

  function handleRequestLeave() {
    if (isSubmitting) {
      return;
    }

    if (isDirty) {
      setShowDiscardConfirm(true);
      return;
    }

    navigate(returnTo);
  }

  function handleConfirmDiscard() {
    setShowDiscardConfirm(false);
    navigate(returnTo);
  }

  function processIncomingFiles(fileList: FileList | File[]) {
    const incoming = Array.from(fileList);
    if (incoming.length === 0) {
      return;
    }

    const validItems: PendingAttachmentItem[] = [];
    const newRejections: string[] = [];

    for (const file of incoming) {
      const result = validateAttachmentFile(file);
      if (!result.valid) {
        newRejections.push(`${file.name}: ${result.error}`);
      } else {
        validItems.push({
          id: createClientFileId(),
          file,
          status: 'pending',
        });
      }
    }

    setRejectedFileErrors(newRejections);
    if (validItems.length > 0) {
      setPendingAttachments((prev) => [...prev, ...validItems]);
    }
  }

  function handleFileInputChange(event: ChangeEvent<HTMLInputElement>) {
    if (event.target.files) {
      processIncomingFiles(event.target.files);
    }
    event.target.value = '';
  }

  function handleDragOver(event: DragEvent<HTMLLabelElement>) {
    event.preventDefault();
    if (!isSubmitting && !createdTicket) {
      setIsDragActive(true);
    }
  }

  function handleDragLeave(event: DragEvent<HTMLLabelElement>) {
    event.preventDefault();
    setIsDragActive(false);
  }

  function handleDrop(event: DragEvent<HTMLLabelElement>) {
    event.preventDefault();
    setIsDragActive(false);

    if (isSubmitting || createdTicket) {
      return;
    }

    if (event.dataTransfer.files && event.dataTransfer.files.length > 0) {
      processIncomingFiles(event.dataTransfer.files);
    }
  }

  function handleRemoveAttachment(itemId: string) {
    setPendingAttachments((prev) => prev.filter((item) => item.id !== itemId));
  }

  async function uploadAttachmentsBatch(
    ticket: TicketDetailDto,
    itemsToUpload: PendingAttachmentItem[],
  ): Promise<boolean> {
    let anyFailed = false;
    const total = itemsToUpload.length;

    for (let index = 0; index < total; index += 1) {
      const current = itemsToUpload[index];
      setUploadProgressText(`Subiendo adjunto ${index + 1} de ${total}...`);
      setPendingAttachments((prev) =>
        prev.map((item) =>
          item.id === current.id
            ? { ...item, status: 'uploading', errorMessage: undefined }
            : item,
        ),
      );

      try {
        await ticketsApi.uploadTicketAttachment(ticket.id, current.file);
        setPendingAttachments((prev) =>
          prev.map((item) =>
            item.id === current.id
              ? { ...item, status: 'uploaded', errorMessage: undefined }
              : item,
          ),
        );
      } catch (error) {
        anyFailed = true;
        const apiError = extractApiError(error);
        setPendingAttachments((prev) =>
          prev.map((item) =>
            item.id === current.id
              ? { ...item, status: 'failed', errorMessage: apiError.message }
              : item,
          ),
        );
      }
    }

    setUploadProgressText(null);
    return !anyFailed;
  }

  function validateForm(): boolean {
    const errors: FieldErrorsState = {};

    const trimmedTitle = title.trim();
    if (!trimmedTitle) {
      errors.title = 'El título del ticket es obligatorio.';
    } else if (trimmedTitle.length > MAX_TITLE_LENGTH) {
      errors.title = `El título no puede superar los ${MAX_TITLE_LENGTH} caracteres.`;
    }

    const parsedCategoryId = Number.parseInt(categoryId, 10);
    if (!Number.isFinite(parsedCategoryId) || parsedCategoryId <= 0) {
      errors.categoryId = 'Selecciona una categoría activa.';
    }

    const trimmedDescription = description.trim();
    if (!trimmedDescription) {
      errors.description = 'La descripción del ticket es obligatoria.';
    } else if (trimmedDescription.length > MAX_DESCRIPTION_LENGTH) {
      errors.description = `La descripción no puede superar los ${MAX_DESCRIPTION_LENGTH} caracteres.`;
    }

    setFieldErrors(errors);
    return Object.keys(errors).length === 0;
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();

    // Evitar doble clic o duplicación si el ticket ya fue creado en Fase 1
    if (isSubmitting || createdTicket !== null) {
      return;
    }

    setSubmitError(null);

    if (!validateForm()) {
      return;
    }

    setIsSubmitting(true);

    let newTicket: TicketDetailDto;
    try {
      newTicket = await ticketsApi.createTicket({
        title: title.trim(),
        description: description.trim(),
        categoryId: Number.parseInt(categoryId, 10),
        priority,
      });
    } catch (error) {
      const apiError = extractApiError(error);
      setFieldErrors({
        title: apiError.fieldErrors.title?.[0],
        categoryId: apiError.fieldErrors.categoryId?.[0],
        priority: apiError.fieldErrors.priority?.[0],
        description: apiError.fieldErrors.description?.[0],
      });
      setSubmitError(apiError.message);
      setIsSubmitting(false);
      return;
    }

    setCreatedTicket(newTicket);

    if (pendingAttachments.length === 0) {
      navigate(`/tickets/${newTicket.id}`, { replace: true });
      return;
    }

    const allUploaded = await uploadAttachmentsBatch(newTicket, pendingAttachments);
    setIsSubmitting(false);

    if (allUploaded) {
      navigate(`/tickets/${newTicket.id}`, { replace: true });
    }
  }

  async function handleRetryFailedAttachments() {
    if (!createdTicket || isSubmitting || failedAttachments.length === 0) {
      return;
    }

    setIsSubmitting(true);
    const allUploaded = await uploadAttachmentsBatch(
      createdTicket,
      failedAttachments,
    );
    setIsSubmitting(false);

    if (allUploaded) {
      navigate(`/tickets/${createdTicket.id}`, { replace: true });
    }
  }

  const isFormLocked = isSubmitting || createdTicket !== null;

  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-5">
      {/* Enlace superior de retorno y encabezado */}
      <div className="flex flex-col gap-2">
        <button
          type="button"
          onClick={handleRequestLeave}
          disabled={isSubmitting}
          className="inline-flex items-center gap-1.5 self-start rounded-sm text-label-md text-primary transition-colors duration-150 ease-state-change hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:opacity-60"
        >
          <ArrowLeft className="h-4 w-4" aria-hidden="true" />
          <span>Volver a Bandeja de Tickets</span>
        </button>

        <h1 className="text-headline-lg-mobile text-on-surface lg:text-headline-lg">
          Crear Ticket
        </h1>
      </div>

      {/* Aviso de fallo parcial de adjuntos tras Fase 1 exitosa */}
      {createdTicket !== null && failedAttachments.length > 0 ? (
        <section
          role="alert"
          aria-label="Fallo parcial en carga de adjuntos"
          className="flex flex-col gap-3 rounded-default border border-accent bg-accent-bg p-4 text-on-accent-bg"
        >
          <div className="flex items-start gap-2.5">
            <AlertCircle className="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
            <div className="flex-1">
              <p className="text-title-sm">
                Ticket{' '}
                <span className="font-mono text-mono-md">
                  {createdTicket.folio}
                </span>{' '}
                creado, pero no se pudieron subir {failedAttachments.length}{' '}
                {failedAttachments.length === 1 ? 'adjunto' : 'adjuntos'}.
              </p>
              <p className="mt-1 text-body-sm">
                El ticket ya quedó registrado; no se volverá a crear uno duplicado.
                Puedes reintentar los archivos fallidos o continuar al detalle.
              </p>
              <ul className="mt-2 list-disc space-y-1 pl-5 text-body-sm">
                {failedAttachments.map((item) => (
                  <li key={item.id}>
                    <span className="font-medium">{item.file.name}</span>:{' '}
                    {item.errorMessage ?? 'Error al subir archivo.'}
                  </li>
                ))}
              </ul>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2 pt-1">
            <button
              type="button"
              disabled={isSubmitting}
              onClick={() => void handleRetryFailedAttachments()}
              className="inline-flex items-center gap-1.5 rounded-sm bg-primary px-4 py-2 text-label-lg text-on-primary transition-colors duration-150 ease-state-change hover:bg-primary-hover focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-60"
            >
              <RefreshCw className="h-4 w-4" aria-hidden="true" />
              <span>
                {isSubmitting ? 'Reintentando...' : 'Reintentar adjuntos fallidos'}
              </span>
            </button>

            <button
              type="button"
              disabled={isSubmitting}
              onClick={() =>
                navigate(`/tickets/${createdTicket.id}`, { replace: true })
              }
              className="inline-flex items-center gap-1.5 rounded-sm border border-border-subtle bg-surface px-4 py-2 text-label-lg text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-60"
            >
              <span>Ir al detalle del ticket</span>
            </button>
          </div>
        </section>
      ) : null}

      {/* Alerta de error de servidor en Fase 1 */}
      {submitError ? (
        <div
          role="alert"
          className="flex items-start gap-2.5 rounded-sm border border-status-sla-breached bg-status-sla-breached-bg px-4 py-3 text-body-sm text-on-status-sla-breached-bg"
        >
          <AlertCircle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
          <span>{submitError}</span>
        </div>
      ) : null}

      {/* Tarjeta principal del formulario */}
      <form
        onSubmit={(event) => void handleSubmit(event)}
        noValidate
        className="flex flex-col gap-5 rounded-default border border-border-subtle bg-surface p-5 sm:p-6"
      >
        {/* Título del ticket */}
        <div className="flex flex-col gap-1.5">
          <div className="flex items-center justify-between gap-2">
            <label
              htmlFor="create-ticket-title"
              className="text-label-md text-on-surface-subtle"
            >
              Título del ticket
            </label>
            <span className="font-mono text-mono-sm tabular-nums text-on-surface-muted">
              {title.length} / {MAX_TITLE_LENGTH}
            </span>
          </div>
          <input
            id="create-ticket-title"
            type="text"
            maxLength={MAX_TITLE_LENGTH}
            required
            disabled={isFormLocked}
            value={title}
            onChange={(event) => {
              setTitle(event.target.value);
              if (fieldErrors.title) {
                setFieldErrors((prev) => ({ ...prev, title: undefined }));
              }
            }}
            placeholder="Resume el incidente o solicitud de forma clara"
            aria-invalid={Boolean(fieldErrors.title)}
            aria-describedby={fieldErrors.title ? 'create-ticket-title-error' : undefined}
            className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface placeholder:text-on-surface-muted transition-colors duration-150 ease-state-change focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary disabled:bg-surface-subtle disabled:opacity-70"
          />
          {fieldErrors.title ? (
            <p
              id="create-ticket-title-error"
              className="text-body-sm text-status-sla-breached"
            >
              {fieldErrors.title}
            </p>
          ) : null}
        </div>

        {/* Categoría y Prioridad (2 columnas) */}
        <div className="grid grid-cols-1 items-start gap-5 md:grid-cols-2">
          {/* Categoría */}
          <div className="flex flex-col gap-1.5">
            <label
              htmlFor="create-ticket-category"
              className="text-label-md text-on-surface-subtle"
            >
              Categoría
            </label>

            {categoriesError ? (
              <div className="flex items-center justify-between gap-2 rounded-sm border border-status-sla-breached bg-status-sla-breached-bg px-3 py-2 text-body-sm text-on-status-sla-breached-bg">
                <span>{categoriesError}</span>
                <button
                  type="button"
                  onClick={() => void loadCategories()}
                  className="inline-flex shrink-0 items-center gap-1 rounded-sm border border-status-sla-breached bg-surface px-2 py-1 text-label-md text-on-status-sla-breached-bg hover:bg-surface-subtle"
                >
                  <RefreshCw className="h-3 w-3" aria-hidden="true" />
                  <span>Reintentar</span>
                </button>
              </div>
            ) : (
              <select
                id="create-ticket-category"
                required
                disabled={isFormLocked || isLoadingCategories}
                value={categoryId}
                onChange={(event) => {
                  setCategoryId(event.target.value);
                  if (fieldErrors.categoryId) {
                    setFieldErrors((prev) => ({ ...prev, categoryId: undefined }));
                  }
                }}
                aria-invalid={Boolean(fieldErrors.categoryId)}
                aria-describedby={
                  fieldErrors.categoryId ? 'create-ticket-category-error' : undefined
                }
                className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface transition-colors duration-150 ease-state-change focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary disabled:bg-surface-subtle disabled:opacity-70"
              >
                <option value="">
                  {isLoadingCategories
                    ? 'Cargando categorías...'
                    : 'Selecciona una categoría'}
                </option>
                {categories.map((category) => (
                  <option key={category.id} value={String(category.id)}>
                    {category.name}
                  </option>
                ))}
              </select>
            )}

            {fieldErrors.categoryId ? (
              <p
                id="create-ticket-category-error"
                className="text-body-sm text-status-sla-breached"
              >
                {fieldErrors.categoryId}
              </p>
            ) : null}
          </div>

          {/* Prioridad con texto auxiliar dinámico SLA (UTC corrido) */}
          <div className="flex flex-col gap-1.5">
            <label
              htmlFor="create-ticket-priority"
              className="text-label-md text-on-surface-subtle"
            >
              Prioridad
            </label>
            <select
              id="create-ticket-priority"
              disabled={isFormLocked}
              value={priority}
              onChange={(event) =>
                setPriority(event.target.value as TicketPriority)
              }
              aria-describedby="create-ticket-sla-helper"
              className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface transition-colors duration-150 ease-state-change focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary disabled:bg-surface-subtle disabled:opacity-70"
            >
              {PRIORITY_OPTIONS.map((option) => (
                <option key={option} value={option}>
                  {formatTicketPriority(option)}
                </option>
              ))}
            </select>

            <div
              id="create-ticket-sla-helper"
              className="flex items-start gap-1.5 text-body-sm text-on-surface-subtle"
            >
              <Clock
                className="mt-0.5 h-3.5 w-3.5 shrink-0 text-primary"
                aria-hidden="true"
              />
              <span className="tabular-nums">
                {isLoadingSla
                  ? 'Consultando política SLA...'
                  : selectedSlaPolicy
                    ? `Primera respuesta: ${formatSlaPolicyDuration(selectedSlaPolicy.firstResponseMinutes)} · Resolución: ${formatSlaPolicyDuration(selectedSlaPolicy.resolutionMinutes)}`
                    : 'Sin política SLA activa para esta prioridad.'}
              </span>
            </div>

            {fieldErrors.priority ? (
              <p className="text-body-sm text-status-sla-breached">
                {fieldErrors.priority}
              </p>
            ) : null}
          </div>
        </div>

        {/* Descripción */}
        <div className="flex flex-col gap-1.5">
          <div className="flex items-center justify-between gap-2">
            <label
              htmlFor="create-ticket-description"
              className="text-label-md text-on-surface-subtle"
            >
              Descripción
            </label>
            <span className="font-mono text-mono-sm tabular-nums text-on-surface-muted">
              {description.length} / {MAX_DESCRIPTION_LENGTH}
            </span>
          </div>
          <textarea
            id="create-ticket-description"
            rows={6}
            maxLength={MAX_DESCRIPTION_LENGTH}
            required
            disabled={isFormLocked}
            value={description}
            onChange={(event) => {
              setDescription(event.target.value);
              if (fieldErrors.description) {
                setFieldErrors((prev) => ({ ...prev, description: undefined }));
              }
            }}
            placeholder="Detalla los pasos para reproducir el problema, mensajes de error o el impacto operativo..."
            aria-invalid={Boolean(fieldErrors.description)}
            aria-describedby={
              fieldErrors.description ? 'create-ticket-description-error' : undefined
            }
            className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface placeholder:text-on-surface-muted transition-colors duration-150 ease-state-change focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary disabled:bg-surface-subtle disabled:opacity-70"
          />
          {fieldErrors.description ? (
            <p
              id="create-ticket-description-error"
              className="text-body-sm text-status-sla-breached"
            >
              {fieldErrors.description}
            </p>
          ) : null}
        </div>

        {/* Zona Drag & Drop de adjuntos */}
        <div className="flex flex-col gap-2">
          <span className="text-label-md text-on-surface-subtle">
            Archivos adjuntos (opcional)
          </span>

          <label
            htmlFor="create-ticket-attachments"
            onDragOver={handleDragOver}
            onDragLeave={handleDragLeave}
            onDrop={handleDrop}
            className={`flex flex-col items-center justify-center gap-1.5 rounded-default border-2 border-dashed p-6 text-center transition-colors duration-150 ease-state-change ${
              isFormLocked
                ? 'cursor-not-allowed border-border-light bg-surface-subtle opacity-60'
                : isDragActive
                  ? 'cursor-pointer border-primary bg-primary-soft/50'
                  : 'cursor-pointer border-border-subtle bg-surface-subtle hover:bg-primary-soft/30'
            }`}
          >
            <CloudUpload className="h-7 w-7 text-primary" aria-hidden="true" />
            <span className="text-label-lg text-on-surface">
              Arrastra y suelta archivos aquí o haz clic para seleccionar
            </span>
            <span className="text-body-sm text-on-surface-muted">
              Máximo 5 MB por archivo. Formatos permitidos:{' '}
              {ALLOWED_ATTACHMENT_FORMATS_TEXT}
            </span>
            <input
              ref={fileInputRef}
              id="create-ticket-attachments"
              type="file"
              multiple
              disabled={isFormLocked}
              accept={ALLOWED_ATTACHMENT_ACCEPT}
              onChange={handleFileInputChange}
              className="sr-only"
            />
          </label>

          {/* Errores inline por archivos rechazados */}
          {rejectedFileErrors.length > 0 ? (
            <div
              role="alert"
              className="rounded-sm border border-status-sla-breached bg-status-sla-breached-bg px-3.5 py-2.5 text-body-sm text-on-status-sla-breached-bg"
            >
              <p className="text-label-md">
                Algunos archivos no se agregaron porque no cumplen las reglas:
              </p>
              <ul className="mt-1 list-disc space-y-0.5 pl-5">
                {rejectedFileErrors.map((msg, idx) => (
                  <li key={`${msg}-${idx}`}>{msg}</li>
                ))}
              </ul>
            </div>
          ) : null}

          {/* Lista de archivos válidos seleccionados */}
          {pendingAttachments.length > 0 ? (
            <ul
              aria-label="Archivos seleccionados"
              className="flex flex-col gap-2"
            >
              {pendingAttachments.map((item) => (
                <li
                  key={item.id}
                  className="flex items-center justify-between gap-3 rounded-sm border border-border-light bg-surface px-3 py-2"
                >
                  <div className="flex min-w-0 items-center gap-2.5">
                    {item.status === 'uploaded' ? (
                      <CheckCircle2
                        className="h-4 w-4 shrink-0 text-status-resolved"
                        aria-hidden="true"
                      />
                    ) : item.status === 'failed' ? (
                      <AlertCircle
                        className="h-4 w-4 shrink-0 text-status-sla-breached"
                        aria-hidden="true"
                      />
                    ) : (
                      <FileText
                        className="h-4 w-4 shrink-0 text-primary"
                        aria-hidden="true"
                      />
                    )}
                    <div className="flex min-w-0 flex-col">
                      <span className="truncate text-body-sm text-on-surface">
                        {item.file.name}
                      </span>
                      <span className="font-mono text-mono-sm tabular-nums text-on-surface-muted">
                        {formatFileSize(item.file.size)}
                        {item.status === 'uploading'
                          ? ' · Subiendo...'
                          : item.status === 'uploaded'
                            ? ' · Subido'
                            : item.status === 'failed'
                              ? ` · Error: ${item.errorMessage ?? 'falló la carga'}`
                              : ''}
                      </span>
                    </div>
                  </div>

                  {!isFormLocked ? (
                    <button
                      type="button"
                      onClick={() => handleRemoveAttachment(item.id)}
                      aria-label={`Eliminar archivo ${item.file.name}`}
                      className="inline-flex h-8 w-8 shrink-0 items-center justify-center rounded-sm text-on-surface-muted transition-colors duration-150 ease-state-change hover:bg-status-sla-breached-bg hover:text-status-sla-breached focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
                    >
                      <Trash2 className="h-4 w-4" aria-hidden="true" />
                    </button>
                  ) : null}
                </li>
              ))}
            </ul>
          ) : null}
        </div>

        {/* Acciones del pie */}
        <div className="flex flex-col-reverse gap-3 border-t border-border-light pt-4 sm:flex-row sm:items-center sm:justify-between">
          <div className="text-body-sm text-on-surface-subtle">
            {uploadProgressText ?? ''}
          </div>

          <div className="flex flex-col-reverse gap-3 sm:flex-row sm:items-center">
            <button
              type="button"
              disabled={isSubmitting}
              onClick={handleRequestLeave}
              className="inline-flex items-center justify-center rounded-sm border border-border-subtle bg-surface px-4 py-2 text-label-lg text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-60"
            >
              Cancelar
            </button>

            {createdTicket === null ? (
              <button
                type="submit"
                disabled={isSubmitting}
                className="inline-flex items-center justify-center rounded-sm bg-primary px-5 py-2 text-label-lg text-on-primary transition-colors duration-150 ease-state-change hover:bg-primary-hover focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-60"
              >
                {isSubmitting
                  ? uploadProgressText ?? 'Creando ticket...'
                  : 'Crear ticket'}
              </button>
            ) : null}
          </div>
        </div>
      </form>

      {/* Diálogo de confirmación para descartar borrador */}
      {showDiscardConfirm ? (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-navy-dark/50 p-4">
          <div
            role="dialog"
            aria-modal="true"
            aria-labelledby="discard-draft-title"
            className="w-full max-w-md rounded-default border border-border-subtle bg-surface p-6"
          >
            <h2
              id="discard-draft-title"
              className="text-headline-md text-on-surface"
            >
              ¿Descartar borrador?
            </h2>
            <p className="mt-2 text-body-md text-on-surface-subtle">
              Tienes cambios sin guardar en el formulario del ticket. Si sales ahora
              perderás la información ingresada y los archivos seleccionados.
            </p>
            <div className="mt-5 flex justify-end gap-2">
              <button
                type="button"
                onClick={() => setShowDiscardConfirm(false)}
                className="rounded-sm border border-border-subtle bg-surface px-4 py-2 text-label-lg text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
              >
                Seguir editando
              </button>
              <button
                type="button"
                onClick={handleConfirmDiscard}
                className="rounded-sm bg-status-sla-breached px-4 py-2 text-label-lg text-on-primary transition-colors duration-150 ease-state-change hover:opacity-90 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
              >
                Descartar y salir
              </button>
            </div>
          </div>
        </div>
      ) : null}
    </div>
  );
}
