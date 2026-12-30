import { useMemo, useState } from 'react';
import type { FormEvent } from 'react';
import { AlertCircle, Lock, MessageSquare, Send } from 'lucide-react';
import { extractApiError } from '../../api/problemDetails';
import { ticketsApi } from '../../api/ticketsApi';
import type { UserRole } from '../../types/auth';
import type { TicketCommentDto, TicketStatus } from '../../types/tickets';
import { formatUtcDateTime } from '../../utils/ticketFormatting';
import {
  canAddInternalNote,
  canCommentOrAttach,
} from '../../utils/ticketStateMachine';

const MAX_COMMENT_LENGTH = 3000;

interface TicketConversationCardProps {
  ticketId: string;
  ticketStatus: TicketStatus;
  requesterId: string;
  userRole: UserRole;
  comments: readonly TicketCommentDto[];
  onCommentCreated: (comment: TicketCommentDto) => void;
}

export function TicketConversationCard({
  ticketId,
  ticketStatus,
  requesterId,
  userRole,
  comments,
  onCommentCreated,
}: TicketConversationCardProps) {
  const [body, setBody] = useState('');
  const [isInternalNote, setIsInternalNote] = useState(false);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);

  const allowComment = canCommentOrAttach(ticketStatus);
  const allowInternalNote = canAddInternalNote(ticketStatus, userRole);

  // Filtro defensivo en UI: nunca renderizar notas internas a Solicitante
  const visibleComments = useMemo(
    () =>
      userRole === 'Solicitante'
        ? comments.filter((comment) => !comment.isInternalNote)
        : comments,
    [comments, userRole],
  );

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();

    if (!allowComment || isSubmitting) {
      return;
    }

    const trimmed = body.trim();
    if (!trimmed) {
      setSubmitError('El contenido del comentario es obligatorio.');
      return;
    }

    if (trimmed.length > MAX_COMMENT_LENGTH) {
      setSubmitError(
        `El comentario no puede superar los ${MAX_COMMENT_LENGTH} caracteres.`,
      );
      return;
    }

    setSubmitError(null);
    setIsSubmitting(true);

    try {
      const created = await ticketsApi.createTicketComment(ticketId, {
        body: trimmed,
        isInternalNote: allowInternalNote ? isInternalNote : false,
      });

      setBody('');
      setIsInternalNote(false);
      onCommentCreated(created);
    } catch (error) {
      const apiError = extractApiError(error);
      setSubmitError(apiError.message);
    } finally {
      setIsSubmitting(false);
    }
  }

  return (
    <section
      aria-labelledby="ticket-conversation-heading"
      className="flex flex-col gap-5 rounded-default border border-border-subtle bg-surface p-5 sm:p-6"
    >
      <div className="flex items-center gap-2 border-b border-border-light pb-3">
        <MessageSquare
          className="h-4 w-4 text-on-surface-subtle"
          aria-hidden="true"
        />
        <h2
          id="ticket-conversation-heading"
          className="text-headline-md text-on-surface"
        >
          Conversación y Notas
        </h2>
        <span className="text-label-md tabular-nums text-on-surface-muted">
          ({visibleComments.length})
        </span>
      </div>

      {/* Hilo cronológico */}
      {visibleComments.length === 0 ? (
        <p className="text-body-sm text-on-surface-muted">
          Aún no hay comentarios en este ticket.
        </p>
      ) : (
        <div className="flex flex-col gap-3">
          {visibleComments.map((comment) => {
            if (comment.isInternalNote) {
              return (
                <article
                  key={comment.id}
                  className="flex flex-col gap-2 rounded-sm border border-accent bg-accent-bg p-4"
                >
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="text-title-sm text-on-accent-bg">
                        {comment.authorName}
                      </span>
                      <span className="inline-flex items-center gap-1 rounded-full bg-accent px-2.5 py-0.5 text-label-md text-on-accent">
                        <Lock className="h-3 w-3" aria-hidden="true" />
                        <span>Nota interna — solo Staff</span>
                      </span>
                    </div>
                    <span className="font-mono text-mono-sm tabular-nums text-on-accent-bg">
                      {formatUtcDateTime(comment.createdAtUtc)}
                    </span>
                  </div>
                  <p className="whitespace-pre-wrap text-body-md text-on-accent-bg">
                    {comment.body}
                  </p>
                </article>
              );
            }

            const isRequesterAuthor = comment.authorId === requesterId;

            return (
              <article
                key={comment.id}
                className="flex flex-col gap-2 rounded-sm border border-border-light bg-surface p-4"
              >
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="text-title-sm text-on-surface">
                      {comment.authorName}
                    </span>
                    <span
                      className={`rounded-full px-2.5 py-0.5 text-label-md ${
                        isRequesterAuthor
                          ? 'bg-surface-subtle text-on-surface-subtle'
                          : 'bg-primary-soft text-on-primary-soft'
                      }`}
                    >
                      {isRequesterAuthor ? 'Solicitante' : 'Soporte'}
                    </span>
                  </div>
                  <span className="font-mono text-mono-sm tabular-nums text-on-surface-muted">
                    {formatUtcDateTime(comment.createdAtUtc)}
                  </span>
                </div>
                <p className="whitespace-pre-wrap text-body-md text-on-surface">
                  {comment.body}
                </p>
              </article>
            );
          })}
        </div>
      )}

      {/* Compositor o aviso de ticket cerrado */}
      {!allowComment ? (
        <div className="rounded-sm border border-border-light bg-surface-subtle px-4 py-3 text-body-sm text-on-surface-subtle">
          Este ticket se encuentra cerrado (estado terminal). No se pueden agregar
          nuevos comentarios ni adjuntos.
        </div>
      ) : (
        <form
          onSubmit={(event) => void handleSubmit(event)}
          noValidate
          className="flex flex-col gap-3 border-t border-border-light pt-4"
        >
          {submitError ? (
            <div
              role="alert"
              className="flex items-start gap-2 rounded-sm border border-status-sla-breached bg-status-sla-breached-bg px-3 py-2 text-body-sm text-on-status-sla-breached-bg"
            >
              <AlertCircle
                className="mt-0.5 h-4 w-4 shrink-0"
                aria-hidden="true"
              />
              <span>{submitError}</span>
            </div>
          ) : null}

          <div className="flex flex-col gap-1.5">
            <div className="flex items-center justify-between gap-2">
              <label
                htmlFor="ticket-comment-input"
                className="text-label-md text-on-surface-subtle"
              >
                {allowInternalNote
                  ? 'Agregar respuesta o nota'
                  : 'Agregar comentario'}
              </label>
              <span className="font-mono text-mono-sm tabular-nums text-on-surface-muted">
                {body.length} / {MAX_COMMENT_LENGTH}
              </span>
            </div>

            <textarea
              id="ticket-comment-input"
              rows={4}
              maxLength={MAX_COMMENT_LENGTH}
              disabled={isSubmitting}
              value={body}
              onChange={(event) => {
                setBody(event.target.value);
                if (submitError) {
                  setSubmitError(null);
                }
              }}
              placeholder={
                allowInternalNote
                  ? 'Escribe una actualización para el solicitante o una nota interna para el equipo...'
                  : 'Escribe una actualización o respuesta para el equipo de soporte...'
              }
              className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface placeholder:text-on-surface-muted transition-colors duration-150 ease-state-change focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary disabled:bg-surface-subtle disabled:opacity-70"
            />
          </div>

          <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
            {allowInternalNote ? (
              <label className="inline-flex cursor-pointer select-none items-center gap-2">
                <input
                  id="ticket-internal-note-checkbox"
                  type="checkbox"
                  disabled={isSubmitting}
                  checked={isInternalNote}
                  onChange={(event) => setIsInternalNote(event.target.checked)}
                  className="h-4 w-4 rounded-sm border-border-subtle text-primary focus:ring-primary"
                />
                <span className="text-label-md text-on-surface">
                  Marcar como Nota interna (solo Staff)
                </span>
              </label>
            ) : (
              <div />
            )}

            <button
              type="submit"
              disabled={isSubmitting}
              className="inline-flex items-center justify-center gap-1.5 self-end rounded-sm bg-primary px-4 py-2 text-label-lg text-on-primary transition-colors duration-150 ease-state-change hover:bg-primary-hover focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-60 sm:self-auto"
            >
              <Send className="h-4 w-4" aria-hidden="true" />
              <span>{isSubmitting ? 'Enviando...' : 'Enviar'}</span>
            </button>
          </div>
        </form>
      )}
    </section>
  );
}
