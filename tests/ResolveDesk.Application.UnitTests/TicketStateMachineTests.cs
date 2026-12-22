using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;
using ResolveDesk.Domain.Services;

namespace ResolveDesk.Application.UnitTests;

public sealed class TicketStateMachineTests
{
    [Theory]
    // Nuevo
    [InlineData(TicketStatus.Nuevo, TicketStatus.Asignado, UserRole.Agente, false)]
    [InlineData(TicketStatus.Nuevo, TicketStatus.Asignado, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Nuevo, TicketStatus.EnProgreso, UserRole.Agente, false)]
    [InlineData(TicketStatus.Nuevo, TicketStatus.EnProgreso, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Nuevo, TicketStatus.Cerrado, UserRole.Administrador, false)]
    // Asignado
    [InlineData(TicketStatus.Asignado, TicketStatus.EnProgreso, UserRole.Agente, false)]
    [InlineData(TicketStatus.Asignado, TicketStatus.EnProgreso, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Asignado, TicketStatus.EnEsperaCliente, UserRole.Agente, false)]
    [InlineData(TicketStatus.Asignado, TicketStatus.EnEsperaCliente, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Asignado, TicketStatus.Cerrado, UserRole.Administrador, false)]
    // EnProgreso
    [InlineData(TicketStatus.EnProgreso, TicketStatus.EnEsperaCliente, UserRole.Agente, false)]
    [InlineData(TicketStatus.EnProgreso, TicketStatus.EnEsperaCliente, UserRole.Administrador, false)]
    [InlineData(TicketStatus.EnProgreso, TicketStatus.Resuelto, UserRole.Agente, false)]
    [InlineData(TicketStatus.EnProgreso, TicketStatus.Resuelto, UserRole.Administrador, false)]
    // EnEsperaCliente
    [InlineData(TicketStatus.EnEsperaCliente, TicketStatus.EnProgreso, UserRole.Solicitante, true)]
    [InlineData(TicketStatus.EnEsperaCliente, TicketStatus.EnProgreso, UserRole.Agente, false)]
    [InlineData(TicketStatus.EnEsperaCliente, TicketStatus.EnProgreso, UserRole.Administrador, false)]
    [InlineData(TicketStatus.EnEsperaCliente, TicketStatus.Resuelto, UserRole.Agente, false)]
    [InlineData(TicketStatus.EnEsperaCliente, TicketStatus.Resuelto, UserRole.Administrador, false)]
    // Resuelto
    [InlineData(TicketStatus.Resuelto, TicketStatus.Cerrado, UserRole.Solicitante, true)]
    [InlineData(TicketStatus.Resuelto, TicketStatus.Cerrado, UserRole.Agente, false)]
    [InlineData(TicketStatus.Resuelto, TicketStatus.Cerrado, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Resuelto, TicketStatus.EnProgreso, UserRole.Solicitante, true)]
    [InlineData(TicketStatus.Resuelto, TicketStatus.EnProgreso, UserRole.Agente, false)]
    [InlineData(TicketStatus.Resuelto, TicketStatus.EnProgreso, UserRole.Administrador, false)]
    public void EnsureCanTransition_ValidTransitionAndAuthorizedRole_Succeeds(
        TicketStatus currentStatus,
        TicketStatus targetStatus,
        UserRole actorRole,
        bool isOwner)
    {
        var exception = Record.Exception(() =>
            TicketStateMachine.EnsureCanTransition(currentStatus, targetStatus, actorRole, isOwner));

        Assert.Null(exception);
        Assert.True(TicketStateMachine.CanTransition(currentStatus, targetStatus, actorRole, isOwner));
    }

    [Theory]
    [InlineData(TicketStatus.Nuevo, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Asignado, UserRole.Administrador, false)]
    [InlineData(TicketStatus.EnProgreso, UserRole.Administrador, false)]
    [InlineData(TicketStatus.EnEsperaCliente, UserRole.Agente, false)]
    [InlineData(TicketStatus.Resuelto, UserRole.Solicitante, true)]
    [InlineData(TicketStatus.Cerrado, UserRole.Administrador, false)]
    public void EnsureCanTransition_FromTerminalCerrado_ThrowsBusinessRuleException(
        TicketStatus targetStatus,
        UserRole actorRole,
        bool isOwner)
    {
        Assert.Throws<BusinessRuleException>(() =>
            TicketStateMachine.EnsureCanTransition(TicketStatus.Cerrado, targetStatus, actorRole, isOwner));

        Assert.False(TicketStateMachine.CanTransition(TicketStatus.Cerrado, targetStatus, actorRole, isOwner));
    }

    [Theory]
    [InlineData(TicketStatus.Nuevo, TicketStatus.Nuevo, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Nuevo, TicketStatus.EnEsperaCliente, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Nuevo, TicketStatus.Resuelto, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Asignado, TicketStatus.Nuevo, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Asignado, TicketStatus.Resuelto, UserRole.Administrador, false)]
    [InlineData(TicketStatus.EnProgreso, TicketStatus.Nuevo, UserRole.Administrador, false)]
    [InlineData(TicketStatus.EnProgreso, TicketStatus.Asignado, UserRole.Administrador, false)]
    [InlineData(TicketStatus.EnProgreso, TicketStatus.Cerrado, UserRole.Administrador, false)]
    [InlineData(TicketStatus.EnEsperaCliente, TicketStatus.Nuevo, UserRole.Administrador, false)]
    [InlineData(TicketStatus.EnEsperaCliente, TicketStatus.Asignado, UserRole.Administrador, false)]
    [InlineData(TicketStatus.EnEsperaCliente, TicketStatus.Cerrado, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Resuelto, TicketStatus.Nuevo, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Resuelto, TicketStatus.Asignado, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Resuelto, TicketStatus.EnEsperaCliente, UserRole.Administrador, false)]
    [InlineData(TicketStatus.Nuevo, (TicketStatus)99, UserRole.Administrador, false)]
    public void EnsureCanTransition_DisallowedOrInvalidTransition_ThrowsBusinessRuleException(
        TicketStatus currentStatus,
        TicketStatus targetStatus,
        UserRole actorRole,
        bool isOwner)
    {
        Assert.Throws<BusinessRuleException>(() =>
            TicketStateMachine.EnsureCanTransition(currentStatus, targetStatus, actorRole, isOwner));

        Assert.False(TicketStateMachine.CanTransition(currentStatus, targetStatus, actorRole, isOwner));
    }

    [Theory]
    // Solicitante (incluso dueño) intentando transiciones restringidas a Agente/Admin
    [InlineData(TicketStatus.Nuevo, TicketStatus.Asignado, UserRole.Solicitante, true)]
    [InlineData(TicketStatus.Nuevo, TicketStatus.EnProgreso, UserRole.Solicitante, true)]
    [InlineData(TicketStatus.Nuevo, TicketStatus.Cerrado, UserRole.Solicitante, true)]
    [InlineData(TicketStatus.Asignado, TicketStatus.EnProgreso, UserRole.Solicitante, true)]
    [InlineData(TicketStatus.Asignado, TicketStatus.EnEsperaCliente, UserRole.Solicitante, true)]
    [InlineData(TicketStatus.Asignado, TicketStatus.Cerrado, UserRole.Solicitante, true)]
    [InlineData(TicketStatus.EnProgreso, TicketStatus.EnEsperaCliente, UserRole.Solicitante, true)]
    [InlineData(TicketStatus.EnProgreso, TicketStatus.Resuelto, UserRole.Solicitante, true)]
    [InlineData(TicketStatus.EnEsperaCliente, TicketStatus.Resuelto, UserRole.Solicitante, true)]
    // Solicitante ajeno intentando transiciones permitidas solo al dueño
    [InlineData(TicketStatus.EnEsperaCliente, TicketStatus.EnProgreso, UserRole.Solicitante, false)]
    [InlineData(TicketStatus.Resuelto, TicketStatus.Cerrado, UserRole.Solicitante, false)]
    [InlineData(TicketStatus.Resuelto, TicketStatus.EnProgreso, UserRole.Solicitante, false)]
    // Agente intentando cierres exclusivos de Administrador
    [InlineData(TicketStatus.Nuevo, TicketStatus.Cerrado, UserRole.Agente, false)]
    [InlineData(TicketStatus.Asignado, TicketStatus.Cerrado, UserRole.Agente, false)]
    public void EnsureCanTransition_ValidTransitionWithoutPermission_ThrowsForbiddenException(
        TicketStatus currentStatus,
        TicketStatus targetStatus,
        UserRole actorRole,
        bool isOwner)
    {
        Assert.Throws<ForbiddenException>(() =>
            TicketStateMachine.EnsureCanTransition(currentStatus, targetStatus, actorRole, isOwner));

        Assert.False(TicketStateMachine.CanTransition(currentStatus, targetStatus, actorRole, isOwner));
    }
}
