import axios from 'axios';

export interface ProblemDetailsPayload {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

export interface ApiError {
  status: number | null;
  title: string;
  detail: string;
  message: string;
  fieldErrors: Record<string, string[]>;
  traceId?: string;
  isNetworkError: boolean;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function toCamelCaseKey(key: string): string {
  if (!key) {
    return key;
  }
  return key.charAt(0).toLowerCase() + key.slice(1);
}

function normalizeFieldErrors(rawErrors: unknown): Record<string, string[]> {
  if (!isRecord(rawErrors)) {
    return {};
  }

  const normalized: Record<string, string[]> = {};
  for (const [key, value] of Object.entries(rawErrors)) {
    if (Array.isArray(value)) {
      const messages = value.filter((item): item is string => typeof item === 'string' && item.trim().length > 0);
      if (messages.length > 0) {
        normalized[toCamelCaseKey(key)] = messages;
      }
    }
  }

  return normalized;
}

function getFallbackMessageByStatus(status: number | null): { title: string; detail: string } {
  switch (status) {
    case 400:
      return {
        title: 'Solicitud inválida',
        detail: 'Revisa los datos ingresados e intenta nuevamente.',
      };
    case 401:
      return {
        title: 'No autorizado',
        detail: 'Tu sesión no es válida o ha expirado. Inicia sesión nuevamente.',
      };
    case 403:
      return {
        title: 'Acceso denegado',
        detail: 'No cuentas con permisos suficientes para realizar esta acción.',
      };
    case 404:
      return {
        title: 'Recurso no encontrado',
        detail: 'El recurso solicitado no existe o ya no está disponible.',
      };
    case 409:
      return {
        title: 'Conflicto de recurso',
        detail: 'La operación entró en conflicto con el estado actual del registro.',
      };
    case 413:
      return {
        title: 'Archivo demasiado grande',
        detail: 'El archivo excede el tamaño máximo permitido.',
      };
    default:
      return {
        title: 'Error inesperado',
        detail: 'Ocurrió un error al procesar la solicitud. Intenta nuevamente.',
      };
  }
}

export function extractApiError(error: unknown): ApiError {
  if (axios.isAxiosError(error)) {
    const response = error.response;

    if (!response) {
      return {
        status: null,
        title: 'Error de conexión',
        detail: 'No se pudo conectar con el servidor. Verifica que la API esté disponible e intenta nuevamente.',
        message: 'No se pudo conectar con el servidor. Verifica que la API esté disponible e intenta nuevamente.',
        fieldErrors: {},
        isNetworkError: true,
      };
    }

    const status = typeof response.status === 'number' ? response.status : null;
    const fallback = getFallbackMessageByStatus(status);
    const data = isRecord(response.data) ? (response.data as ProblemDetailsPayload) : null;

    const fieldErrors = normalizeFieldErrors(data?.errors);
    const firstValidationMessage = Object.values(fieldErrors)[0]?.[0];

    const title =
      typeof data?.title === 'string' && data.title.trim().length > 0 ? data.title.trim() : fallback.title;
    const detail =
      typeof data?.detail === 'string' && data.detail.trim().length > 0
        ? data.detail.trim()
        : firstValidationMessage || fallback.detail;
    const traceId = typeof data?.traceId === 'string' ? data.traceId : undefined;

    return {
      status,
      title,
      detail,
      message: detail,
      fieldErrors,
      traceId,
      isNetworkError: false,
    };
  }

  if (error instanceof Error) {
    const message = error.message.trim() || 'Ocurrió un error inesperado.';
    return {
      status: null,
      title: 'Error',
      detail: message,
      message,
      fieldErrors: {},
      isNetworkError: false,
    };
  }

  return {
    status: null,
    title: 'Error inesperado',
    detail: 'Ocurrió un error inesperado al procesar la solicitud.',
    message: 'Ocurrió un error inesperado al procesar la solicitud.',
    fieldErrors: {},
    isNetworkError: false,
  };
}
