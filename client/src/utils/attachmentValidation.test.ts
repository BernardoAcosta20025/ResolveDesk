import { describe, expect, it } from 'vitest';
import {
  ALLOWED_ATTACHMENT_ACCEPT,
  ALLOWED_ATTACHMENT_EXTENSIONS,
  MAX_ATTACHMENT_SIZE_BYTES,
  validateAttachmentFile,
} from './attachmentValidation';

describe('attachmentValidation — alineado a AttachmentFileValidator.cs', () => {
  it('exporta exactamente las 9 extensiones permitidas sin .log', () => {
    expect(ALLOWED_ATTACHMENT_EXTENSIONS).toEqual([
      '.pdf',
      '.png',
      '.jpg',
      '.jpeg',
      '.webp',
      '.txt',
      '.csv',
      '.docx',
      '.xlsx',
    ]);
    expect(ALLOWED_ATTACHMENT_ACCEPT).toBe(
      '.pdf,.png,.jpg,.jpeg,.webp,.txt,.csv,.docx,.xlsx',
    );
    expect(ALLOWED_ATTACHMENT_ACCEPT).not.toContain('.log');
  });

  it('acepta archivos válidos de cada extensión permitida hasta 5 MB exactos', () => {
    for (const ext of ALLOWED_ATTACHMENT_EXTENSIONS) {
      const result = validateAttachmentFile({
        name: `evidencia${ext.toUpperCase()}`,
        size: MAX_ATTACHMENT_SIZE_BYTES,
      });
      expect(result).toEqual({ valid: true });
    }
  });

  it('rechaza archivos .log, .svg, .exe y archivos sin extensión', () => {
    const logResult = validateAttachmentFile({ name: 'diagnostico.log', size: 1024 });
    expect(logResult.valid).toBe(false);

    const svgResult = validateAttachmentFile({ name: 'icono.svg', size: 512 });
    expect(svgResult.valid).toBe(false);

    const exeResult = validateAttachmentFile({ name: 'installer.exe', size: 4096 });
    expect(exeResult.valid).toBe(false);

    const noExtResult = validateAttachmentFile({ name: 'archivo_sin_extension', size: 512 });
    expect(noExtResult.valid).toBe(false);
  });

  it('rechaza archivos vacíos (0 bytes) y archivos mayores a 5,242,880 bytes', () => {
    const emptyResult = validateAttachmentFile({ name: 'vacio.txt', size: 0 });
    expect(emptyResult).toEqual({
      valid: false,
      error: 'El archivo adjunto no puede estar vacío.',
    });

    const oversizedResult = validateAttachmentFile({
      name: 'grande.pdf',
      size: MAX_ATTACHMENT_SIZE_BYTES + 1,
    });
    expect(oversizedResult).toEqual({
      valid: false,
      error: 'El archivo excede el tamaño máximo permitido de 5 MB.',
    });
  });
});
