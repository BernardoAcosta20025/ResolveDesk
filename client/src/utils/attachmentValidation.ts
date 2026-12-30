export const MAX_ATTACHMENT_SIZE_BYTES = 5 * 1024 * 1024; // 5,242,880 bytes (5 MB)

export const ALLOWED_ATTACHMENT_EXTENSIONS = [
  '.pdf',
  '.png',
  '.jpg',
  '.jpeg',
  '.webp',
  '.txt',
  '.csv',
  '.docx',
  '.xlsx',
] as const;

export const ALLOWED_ATTACHMENT_ACCEPT = ALLOWED_ATTACHMENT_EXTENSIONS.join(',');

export const ALLOWED_ATTACHMENT_FORMATS_TEXT =
  'PDF, PNG, JPG, JPEG, WEBP, TXT, CSV, DOCX, XLSX';

export type AttachmentValidationResult =
  | { valid: true }
  | { valid: false; error: string };

const ALLOWED_EXTENSION_SET = new Set<string>(ALLOWED_ATTACHMENT_EXTENSIONS);

function extractLowercaseExtension(fileName: string): string {
  const normalized = fileName.replace(/\\/g, '/').trim();
  const baseName = normalized.split('/').pop() ?? '';
  const lastDotIndex = baseName.lastIndexOf('.');

  if (lastDotIndex <= 0 || lastDotIndex === baseName.length - 1) {
    return '';
  }

  return baseName.slice(lastDotIndex).toLowerCase();
}

export function validateAttachmentFile(
  file: Pick<File, 'name' | 'size'>,
): AttachmentValidationResult {
  const trimmedName = file.name.trim();
  if (!trimmedName) {
    return {
      valid: false,
      error: 'El nombre del archivo adjunto es obligatorio.',
    };
  }

  const extension = extractLowercaseExtension(trimmedName);
  if (!extension) {
    return {
      valid: false,
      error: 'El archivo adjunto debe incluir una extensión válida.',
    };
  }

  if (!ALLOWED_EXTENSION_SET.has(extension)) {
    return {
      valid: false,
      error: `La extensión '${extension}' no está permitida. Formatos válidos: ${ALLOWED_ATTACHMENT_FORMATS_TEXT}.`,
    };
  }

  if (file.size <= 0) {
    return {
      valid: false,
      error: 'El archivo adjunto no puede estar vacío.',
    };
  }

  if (file.size > MAX_ATTACHMENT_SIZE_BYTES) {
    return {
      valid: false,
      error: 'El archivo excede el tamaño máximo permitido de 5 MB.',
    };
  }

  return { valid: true };
}
