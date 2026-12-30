import { useRef, useState } from 'react';
import type { ChangeEvent } from 'react';
import {
  AlertCircle,
  Download,
  FileText,
  Paperclip,
  Upload,
} from 'lucide-react';
import { extractApiError } from '../../api/problemDetails';
import { ticketsApi } from '../../api/ticketsApi';
import type { TicketAttachmentDto, TicketStatus } from '../../types/tickets';
import {
  ALLOWED_ATTACHMENT_ACCEPT,
  ALLOWED_ATTACHMENT_FORMATS_TEXT,
  validateAttachmentFile,
} from '../../utils/attachmentValidation';
import { formatFileSize, formatUtcDateTime } from '../../utils/ticketFormatting';
import { canCommentOrAttach } from '../../utils/ticketStateMachine';

interface TicketAttachmentsCardProps {
  ticketId: string;
  ticketStatus: TicketStatus;
  attachments: readonly TicketAttachmentDto[];
  onAttachmentUploaded: (attachment: TicketAttachmentDto) => void;
}

export function TicketAttachmentsCard({
  ticketId,
  ticketStatus,
  attachments,
  onAttachmentUploaded,
}: TicketAttachmentsCardProps) {
  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const [isUploading, setIsUploading] = useState(false);
  const [uploadError, setUploadError] = useState<string | null>(null);
  const [downloadingId, setDownloadingId] = useState<string | null>(null);
  const [downloadError, setDownloadError] = useState<string | null>(null);

  const allowUpload = canCommentOrAttach(ticketStatus);

  async function handleFileSelected(event: ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0];
    event.target.value = '';

    if (!file || !allowUpload || isUploading) {
      return;
    }

    setUploadError(null);
    const validation = validateAttachmentFile(file);
    if (!validation.valid) {
      setUploadError(`${file.name}: ${validation.error}`);
      return;
    }

    setIsUploading(true);
    try {
      const created = await ticketsApi.uploadTicketAttachment(ticketId, file);
      onAttachmentUploaded(created);
    } catch (error) {
      const apiError = extractApiError(error);
      setUploadError(apiError.message);
    } finally {
      setIsUploading(false);
    }
  }

  async function handleDownload(attachment: TicketAttachmentDto) {
    if (downloadingId) {
      return;
    }

    setDownloadError(null);
    setDownloadingId(attachment.id);
    try {
      await ticketsApi.downloadTicketAttachment(
        ticketId,
        attachment.id,
        attachment.fileName,
      );
    } catch (error) {
      const apiError = extractApiError(error);
      setDownloadError(
        `No se pudo descargar "${attachment.fileName}": ${apiError.message}`,
      );
    } finally {
      setDownloadingId(null);
    }
  }

  return (
    <section
      aria-labelledby="ticket-attachments-heading"
      className="flex flex-col gap-4 rounded-default border border-border-subtle bg-surface p-5 sm:p-6"
    >
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border-light pb-3">
        <div className="flex items-center gap-2">
          <Paperclip
            className="h-4 w-4 text-on-surface-subtle"
            aria-hidden="true"
          />
          <h2
            id="ticket-attachments-heading"
            className="text-headline-md text-on-surface"
          >
            Archivos adjuntos
          </h2>
          <span className="text-label-md tabular-nums text-on-surface-muted">
            ({attachments.length})
          </span>
        </div>

        {allowUpload ? (
          <div>
            <input
              ref={fileInputRef}
              id="detail-attachment-input"
              type="file"
              accept={ALLOWED_ATTACHMENT_ACCEPT}
              disabled={isUploading}
              onChange={(event) => void handleFileSelected(event)}
              className="sr-only"
            />
            <button
              type="button"
              disabled={isUploading}
              onClick={() => fileInputRef.current?.click()}
              className="inline-flex items-center gap-1.5 rounded-sm border border-border-subtle bg-surface px-3 py-1.5 text-label-md text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-60"
            >
              <Upload className="h-3.5 w-3.5 text-primary" aria-hidden="true" />
              <span>{isUploading ? 'Subiendo...' : 'Subir adjunto'}</span>
            </button>
          </div>
        ) : null}
      </div>

      {allowUpload ? (
        <p className="text-body-sm text-on-surface-muted">
          Máximo 5 MB por archivo. Formatos permitidos:{' '}
          {ALLOWED_ATTACHMENT_FORMATS_TEXT}.
        </p>
      ) : null}

      {uploadError ? (
        <div
          role="alert"
          className="flex items-start gap-2 rounded-sm border border-status-sla-breached bg-status-sla-breached-bg px-3 py-2 text-body-sm text-on-status-sla-breached-bg"
        >
          <AlertCircle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
          <span>{uploadError}</span>
        </div>
      ) : null}

      {downloadError ? (
        <div
          role="alert"
          className="flex items-start gap-2 rounded-sm border border-status-sla-breached bg-status-sla-breached-bg px-3 py-2 text-body-sm text-on-status-sla-breached-bg"
        >
          <AlertCircle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
          <span>{downloadError}</span>
        </div>
      ) : null}

      {attachments.length === 0 ? (
        <p className="text-body-sm text-on-surface-muted">
          Este ticket todavía no tiene archivos adjuntos.
        </p>
      ) : (
        <ul className="divide-y divide-border-light">
          {attachments.map((attachment) => {
            const isDownloading = downloadingId === attachment.id;
            return (
              <li
                key={attachment.id}
                className="flex flex-col gap-2 py-3 first:pt-0 last:pb-0 sm:flex-row sm:items-center sm:justify-between"
              >
                <div className="flex min-w-0 items-start gap-3">
                  <FileText
                    className="mt-0.5 h-5 w-5 shrink-0 text-primary"
                    aria-hidden="true"
                  />
                  <div className="flex min-w-0 flex-col gap-0.5">
                    <span className="truncate text-body-md text-on-surface">
                      {attachment.fileName}
                    </span>
                    <div className="flex flex-wrap items-center gap-x-2.5 gap-y-0.5 text-on-surface-muted">
                      <span className="font-mono text-mono-sm">
                        {attachment.contentType}
                      </span>
                      <span className="font-mono text-mono-sm tabular-nums">
                        {formatFileSize(attachment.sizeBytes)}
                      </span>
                      <span className="text-body-sm">
                        Subido por {attachment.uploadedByName}
                      </span>
                      <span className="font-mono text-mono-sm tabular-nums">
                        {formatUtcDateTime(attachment.uploadedAtUtc)}
                      </span>
                    </div>
                  </div>
                </div>

                <button
                  type="button"
                  disabled={isDownloading}
                  onClick={() => void handleDownload(attachment)}
                  className="inline-flex shrink-0 items-center justify-center gap-1.5 self-start rounded-sm border border-border-subtle bg-surface px-3 py-1.5 text-label-md text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-60 sm:self-auto"
                >
                  <Download
                    className="h-3.5 w-3.5 text-on-surface-subtle"
                    aria-hidden="true"
                  />
                  <span>{isDownloading ? 'Descargando...' : 'Descargar'}</span>
                </button>
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}
