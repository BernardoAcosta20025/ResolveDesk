import { describe, expect, it } from 'vitest';
import {
  canAddInternalNote,
  canAssignTicket,
  canCommentOrAttach,
  canEditTicket,
  canTransitionStatus,
  getAllowedStatusTransitions,
} from './ticketStateMachine';

describe('ticketStateMachine — transiciones válidas y RBAC espejo de TicketStateMachine.cs', () => {
  it('en estado Cerrado devuelve arreglo vacío para todos los roles', () => {
    expect(getAllowedStatusTransitions('Cerrado', 'Solicitante', true)).toEqual([]);
    expect(getAllowedStatusTransitions('Cerrado', 'Agente', false)).toEqual([]);
    expect(getAllowedStatusTransitions('Cerrado', 'Administrador', false)).toEqual([]);
  });

  it('en estado Nuevo permite a Agente pasar a EnProgreso o Asignado, y a Administrador además Cerrado', () => {
    const agentTargets = getAllowedStatusTransitions('Nuevo', 'Agente', false).map(
      (t) => t.targetStatus,
    );
    const adminTargets = getAllowedStatusTransitions('Nuevo', 'Administrador', false).map(
      (t) => t.targetStatus,
    );

    expect(agentTargets).toEqual(['EnProgreso', 'Asignado']);
    expect(adminTargets).toEqual(['EnProgreso', 'Asignado', 'Cerrado']);
    expect(getAllowedStatusTransitions('Nuevo', 'Solicitante', true)).toEqual([]);
  });

  it('en estado Asignado restringe cierre directo únicamente a Administrador', () => {
    expect(canTransitionStatus('Asignado', 'EnProgreso', 'Agente', false)).toBe(true);
    expect(canTransitionStatus('Asignado', 'EnEsperaCliente', 'Agente', false)).toBe(true);
    expect(canTransitionStatus('Asignado', 'Cerrado', 'Agente', false)).toBe(false);
    expect(canTransitionStatus('Asignado', 'Cerrado', 'Administrador', false)).toBe(true);
    expect(getAllowedStatusTransitions('Asignado', 'Solicitante', true)).toEqual([]);
  });

  it('en estado EnEsperaCliente permite al Solicitante dueño reanudar a EnProgreso, pero no a un tercero', () => {
    const ownerOptions = getAllowedStatusTransitions('EnEsperaCliente', 'Solicitante', true);
    expect(ownerOptions).toHaveLength(1);
    expect(ownerOptions[0]).toMatchObject({
      targetStatus: 'EnProgreso',
      label: 'Responder y reanudar',
    });

    expect(getAllowedStatusTransitions('EnEsperaCliente', 'Solicitante', false)).toEqual([]);

    const agentTargets = getAllowedStatusTransitions('EnEsperaCliente', 'Agente', false).map(
      (t) => t.targetStatus,
    );
    expect(agentTargets).toEqual(['EnProgreso', 'Resuelto']);
  });

  it('en estado Resuelto separa Confirmar cierre (Cerrado) y Reabrir ticket (EnProgreso) para dueño y Staff', () => {
    const ownerOptions = getAllowedStatusTransitions('Resuelto', 'Solicitante', true);
    expect(ownerOptions.map((o) => ({ target: o.targetStatus, label: o.label }))).toEqual([
      { target: 'Cerrado', label: 'Confirmar cierre' },
      { target: 'EnProgreso', label: 'Reabrir ticket' },
    ]);

    expect(getAllowedStatusTransitions('Resuelto', 'Solicitante', false)).toEqual([]);
    expect(getAllowedStatusTransitions('Resuelto', 'Agente', false)).toHaveLength(2);
    expect(getAllowedStatusTransitions('Resuelto', 'Administrador', false)).toHaveLength(2);
  });

  it('evalúa correctamente helpers RBAC de edición, asignación, notas internas y comentarios/adjuntos', () => {
    // Edición
    expect(canEditTicket('Nuevo', 'Solicitante', true)).toBe(true);
    expect(canEditTicket('Nuevo', 'Solicitante', false)).toBe(false);
    expect(canEditTicket('Asignado', 'Solicitante', true)).toBe(false);
    expect(canEditTicket('EnProgreso', 'Agente', false)).toBe(true);
    expect(canEditTicket('Resuelto', 'Administrador', false)).toBe(true);
    expect(canEditTicket('Cerrado', 'Administrador', false)).toBe(false);

    // Asignación y notas internas
    expect(canAssignTicket('Nuevo', 'Solicitante')).toBe(false);
    expect(canAssignTicket('Nuevo', 'Agente')).toBe(true);
    expect(canAssignTicket('Cerrado', 'Administrador')).toBe(false);

    expect(canAddInternalNote('EnProgreso', 'Solicitante')).toBe(false);
    expect(canAddInternalNote('EnProgreso', 'Agente')).toBe(true);
    expect(canAddInternalNote('Cerrado', 'Administrador')).toBe(false);

    // Comentarios y adjuntos
    expect(canCommentOrAttach('Nuevo')).toBe(true);
    expect(canCommentOrAttach('Resuelto')).toBe(true);
    expect(canCommentOrAttach('Cerrado')).toBe(false);
  });
});
