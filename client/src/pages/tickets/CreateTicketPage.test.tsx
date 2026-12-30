import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { AxiosError, AxiosHeaders } from 'axios';
import type { AxiosResponse, InternalAxiosRequestConfig } from 'axios';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { categoriesApi } from '../../api/categoriesApi';
import { slaPoliciesApi } from '../../api/slaPoliciesApi';
import { ticketsApi } from '../../api/ticketsApi';
import type {
  CategoryDto,
  SlaPolicyDto,
  TicketAttachmentDto,
  TicketDetailDto,
} from '../../types/tickets';
import { MAX_ATTACHMENT_SIZE_BYTES } from '../../utils/attachmentValidation';
import { CreateTicketPage } from './CreateTicketPage';

const SAMPLE_CATEGORIES: CategoryDto[] = [
  { id: 1, name: 'Soporte Técnico', description: 'TI', isActive: true },
  { id: 2, name: 'Accesos y Cuentas', description: 'IAM', isActive: true },
];

const SAMPLE_SLA_POLICIES: SlaPolicyDto[] = [
  {
    id: 1,
    priority: 'Baja',
    firstResponseMinutes: 240,
    resolutionMinutes: 2880,
    isActive: true,
  },
  {
    id: 2,
    priority: 'Media',
    firstResponseMinutes: 120,
    resolutionMinutes: 1440,
    isActive: true,
  },
  {
    id: 3,
    priority: 'Alta',
    firstResponseMinutes: 30,
    resolutionMinutes: 480,
    isActive: true,
  },
  {
    id: 4,
    priority: 'Critica',
    firstResponseMinutes: 15,
    resolutionMinutes: 120,
    isActive: true,
  },
];

function createTicketDetail(
  overrides: Partial<TicketDetailDto> = {},
): TicketDetailDto {
  return {
    id: 'ticket-created-1',
    folio: 'TCK-2026-0050',
    title: 'Error de acceso a correo',
    description: 'Se cierra la sesión al adjuntar documentos.',
    status: 'Nuevo',
    priority: 'Alta',
    categoryId: 1,
    categoryName: 'Soporte Técnico',
    requesterId: 'user-1',
    requesterName: 'Sofía Ramírez',
    assignedAgentId: null,
    assignedAgentName: null,
    createdAtUtc: '2026-12-29T10:00:00Z',
    firstResponseAtUtc: null,
    resolvedAtUtc: null,
    closedAtUtc: null,
    slaDueAtUtc: '2026-12-29T18:00:00Z',
    slaPausedAtUtc: null,
    slaAccumulatedPausedSeconds: 0,
    slaWarningSentAtUtc: null,
    slaBreachedAtUtc: null,
    isSlaBreached: false,
    slaStatus: 'OnTrack',
    rowVersion: 1,
    ...overrides,
  };
}

function createAttachmentDto(fileName: string): TicketAttachmentDto {
  return {
    id: `att-${fileName}`,
    ticketId: 'ticket-created-1',
    uploadedById: 'user-1',
    uploadedByName: 'Sofía Ramírez',
    fileName,
    contentType: 'application/pdf',
    sizeBytes: 2048,
    uploadedAtUtc: '2026-12-29T10:01:00Z',
  };
}

function createApiError(status: number, detail: string): AxiosError {
  const config: InternalAxiosRequestConfig = {
    headers: new AxiosHeaders(),
  };
  const response: AxiosResponse = {
    status,
    statusText: 'Error',
    headers: {},
    config,
    data: {
      status,
      title: 'Error de solicitud',
      detail,
    },
  };
  return new AxiosError('Request failed', 'ERR_BAD_REQUEST', config, null, response);
}

function renderCreatePage() {
  return render(
    <MemoryRouter initialEntries={['/tickets/new']}>
      <Routes>
        <Route path="/tickets" element={<div>Bandeja de Tickets Destino</div>} />
        <Route path="/tickets/new" element={<CreateTicketPage />} />
        <Route
          path="/tickets/:id"
          element={<div>Detalle del Ticket Creado</div>}
        />
      </Routes>
    </MemoryRouter>,
  );
}

describe('V5 CreateTicketPage — SLA dinámico UTC, adjuntos en 2 pasos y protección de borrador', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.spyOn(categoriesApi, 'getCategories').mockResolvedValue(SAMPLE_CATEGORIES);
    vi.spyOn(slaPoliciesApi, 'getSlaPolicies').mockResolvedValue(
      SAMPLE_SLA_POLICIES,
    );
  });

  it('carga categorías dinámicas y muestra ayuda SLA en tiempo corrido UTC sin horas hábiles ni prefijos numéricos', async () => {
    const user = userEvent.setup();
    renderCreatePage();

    const categorySelect = screen.getByLabelText('Categoría');
    await waitFor(() => {
      expect(within(categorySelect).getByText('Soporte Técnico')).toBeInTheDocument();
    });

    const prioritySelect = screen.getByLabelText('Prioridad');
    const optionTexts = Array.from(prioritySelect.querySelectorAll('option')).map(
      (opt) => opt.textContent,
    );
    expect(optionTexts).toEqual(['Baja', 'Media', 'Alta', 'Crítica']);

    // Por defecto Media: 120 min (2 horas) / 1440 min (24 horas corridas UTC)
    const slaHelper = await screen.findByText(/Primera respuesta:/i);
    expect(slaHelper.textContent).toContain('24 horas corridas (UTC)');
    expect(slaHelper.textContent?.toLowerCase()).not.toContain('hábiles');

    // Al cambiar a Crítica: 15 min / 2 horas corridas (UTC)
    await user.selectOptions(prioritySelect, 'Critica');
    expect(slaHelper.textContent).toContain('15 min');
    expect(slaHelper.textContent).toContain('2 horas corridas (UTC)');
  });

  it('valida campos requeridos inline y rechaza adjuntos .log o mayores a 5 MB con error explícito', async () => {
    const user = userEvent.setup();
    const createTicketSpy = vi.spyOn(ticketsApi, 'createTicket');
    renderCreatePage();

    await waitFor(() => {
      expect(screen.getByText('Soporte Técnico')).toBeInTheDocument();
    });

    // Envío vacío -> muestra errores inline y no llama API
    await user.click(screen.getByRole('button', { name: 'Crear ticket' }));
    expect(
      screen.getByText('El título del ticket es obligatorio.'),
    ).toBeInTheDocument();
    expect(
      screen.getByText('Selecciona una categoría activa.'),
    ).toBeInTheDocument();
    expect(
      screen.getByText('La descripción del ticket es obligatoria.'),
    ).toBeInTheDocument();
    expect(createTicketSpy).not.toHaveBeenCalled();

    // Rechazo de archivo .log y archivo > 5 MB
    const fileInput = document.getElementById(
      'create-ticket-attachments',
    ) as HTMLInputElement;
    const logFile = new File(['error log'], 'sistema.log', {
      type: 'text/plain',
    });
    const oversizedFile = new File(['x'], 'pesado.pdf', {
      type: 'application/pdf',
    });
    Object.defineProperty(oversizedFile, 'size', {
      value: MAX_ATTACHMENT_SIZE_BYTES + 10,
    });

    fireEvent.change(fileInput, {
      target: { files: [logFile, oversizedFile] },
    });

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('sistema.log');
    expect(alert).toHaveTextContent('pesado.pdf');
    expect(alert).toHaveTextContent('5 MB');
  });

  it('crea ticket y sube adjuntos en 2 pasos redirigiendo al detalle al concluir', async () => {
    const user = userEvent.setup();
    const created = createTicketDetail();
    const createTicketSpy = vi
      .spyOn(ticketsApi, 'createTicket')
      .mockResolvedValue(created);
    const uploadSpy = vi
      .spyOn(ticketsApi, 'uploadTicketAttachment')
      .mockResolvedValue(createAttachmentDto('evidencia.pdf'));

    renderCreatePage();

    await waitFor(() => {
      expect(screen.getByText('Soporte Técnico')).toBeInTheDocument();
    });

    await user.type(
      screen.getByLabelText('Título del ticket'),
      'Error de acceso a correo',
    );
    await user.selectOptions(screen.getByLabelText('Categoría'), '1');
    await user.selectOptions(screen.getByLabelText('Prioridad'), 'Alta');
    await user.type(
      screen.getByLabelText('Descripción'),
      'Se cierra la sesión al adjuntar documentos.',
    );

    const fileInput = document.getElementById(
      'create-ticket-attachments',
    ) as HTMLInputElement;
    const validFile = new File(['%PDF-1.4 contenido'], 'evidencia.pdf', {
      type: 'application/pdf',
    });
    fireEvent.change(fileInput, { target: { files: [validFile] } });

    expect(screen.getByText('evidencia.pdf')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Crear ticket' }));

    await waitFor(() => {
      expect(screen.getByText('Detalle del Ticket Creado')).toBeInTheDocument();
    });

    expect(createTicketSpy).toHaveBeenCalledTimes(1);
    expect(createTicketSpy).toHaveBeenCalledWith({
      title: 'Error de acceso a correo',
      description: 'Se cierra la sesión al adjuntar documentos.',
      categoryId: 1,
      priority: 'Alta',
    });
    expect(uploadSpy).toHaveBeenCalledTimes(1);
    expect(uploadSpy).toHaveBeenCalledWith('ticket-created-1', validFile);
  });

  it('ante fallo parcial de adjunto bloquea reenvío de POST /api/tickets y permite reintentar solo el adjunto fallido', async () => {
    const user = userEvent.setup();
    const created = createTicketDetail({ folio: 'TCK-2026-0077' });
    const createTicketSpy = vi
      .spyOn(ticketsApi, 'createTicket')
      .mockResolvedValue(created);
    const uploadSpy = vi
      .spyOn(ticketsApi, 'uploadTicketAttachment')
      .mockRejectedValueOnce(createApiError(400, 'Contenido binario inválido.'))
      .mockResolvedValueOnce(createAttachmentDto('captura.png'));

    renderCreatePage();

    await waitFor(() => {
      expect(screen.getByText('Soporte Técnico')).toBeInTheDocument();
    });

    await user.type(screen.getByLabelText('Título del ticket'), 'Falla VPN');
    await user.selectOptions(screen.getByLabelText('Categoría'), '1');
    await user.type(
      screen.getByLabelText('Descripción'),
      'No conecta desde oficina remota.',
    );

    const fileInput = document.getElementById(
      'create-ticket-attachments',
    ) as HTMLInputElement;
    const pngFile = new File(['png-bytes'], 'captura.png', {
      type: 'image/png',
    });
    fireEvent.change(fileInput, { target: { files: [pngFile] } });

    await user.click(screen.getByRole('button', { name: 'Crear ticket' }));

    const partialAlert = await screen.findByRole('alert', {
      name: 'Fallo parcial en carga de adjuntos',
    });
    expect(partialAlert).toHaveTextContent('TCK-2026-0077');
    expect(partialAlert).toHaveTextContent('captura.png');
    expect(partialAlert).toHaveTextContent('Contenido binario inválido.');

    // El botón Crear ticket ya no existe para evitar duplicar el ticket
    expect(
      screen.queryByRole('button', { name: 'Crear ticket' }),
    ).not.toBeInTheDocument();
    expect(
      screen.getByRole('button', { name: 'Ir al detalle del ticket' }),
    ).toBeInTheDocument();

    // Reintentar adjuntos fallidos llama únicamente a uploadTicketAttachment
    await user.click(
      screen.getByRole('button', { name: 'Reintentar adjuntos fallidos' }),
    );

    await waitFor(() => {
      expect(screen.getByText('Detalle del Ticket Creado')).toBeInTheDocument();
    });

    expect(createTicketSpy).toHaveBeenCalledTimes(1);
    expect(uploadSpy).toHaveBeenCalledTimes(2);
    expect(uploadSpy).toHaveBeenNthCalledWith(2, 'ticket-created-1', pngFile);
  });

  it('pide confirmación al cancelar cuando existen cambios sin guardar', async () => {
    const user = userEvent.setup();
    renderCreatePage();

    await waitFor(() => {
      expect(screen.getByText('Soporte Técnico')).toBeInTheDocument();
    });

    await user.type(
      screen.getByLabelText('Título del ticket'),
      'Borrador en progreso',
    );
    await user.click(screen.getByRole('button', { name: 'Cancelar' }));

    const dialog = screen.getByRole('dialog');
    expect(within(dialog).getByText('¿Descartar borrador?')).toBeInTheDocument();

    // Seguir editando mantiene la vista
    await user.click(within(dialog).getByRole('button', { name: 'Seguir editando' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.getByLabelText('Título del ticket')).toHaveValue(
      'Borrador en progreso',
    );

    // Volver y confirmar descarte navega a /tickets
    await user.click(
      screen.getByRole('button', { name: 'Volver a Bandeja de Tickets' }),
    );
    await user.click(
      screen.getByRole('button', { name: 'Descartar y salir' }),
    );

    expect(screen.getByText('Bandeja de Tickets Destino')).toBeInTheDocument();
  });
});
