using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Domain.Services;

public static class TicketStateMachine
{
    private readonly record struct TransitionPermission(
        bool AllowOwnerRequester,
        bool AllowAgent,
        bool AllowAdmin)
    {
        public bool IsAllowed(UserRole role, bool isOwner) => role switch
        {
            UserRole.Solicitante => AllowOwnerRequester && isOwner,
            UserRole.Agente => AllowAgent,
            UserRole.Administrador => AllowAdmin,
            _ => false
        };
    }

    private static readonly IReadOnlyDictionary<(TicketStatus From, TicketStatus To), TransitionPermission> Transitions =
        new Dictionary<(TicketStatus, TicketStatus), TransitionPermission>
        {
            [(TicketStatus.Nuevo, TicketStatus.Asignado)] = new(AllowOwnerRequester: false, AllowAgent: true, AllowAdmin: true),
            [(TicketStatus.Nuevo, TicketStatus.EnProgreso)] = new(AllowOwnerRequester: false, AllowAgent: true, AllowAdmin: true),
            [(TicketStatus.Nuevo, TicketStatus.Cerrado)] = new(AllowOwnerRequester: false, AllowAgent: false, AllowAdmin: true),

            [(TicketStatus.Asignado, TicketStatus.EnProgreso)] = new(AllowOwnerRequester: false, AllowAgent: true, AllowAdmin: true),
            [(TicketStatus.Asignado, TicketStatus.EnEsperaCliente)] = new(AllowOwnerRequester: false, AllowAgent: true, AllowAdmin: true),
            [(TicketStatus.Asignado, TicketStatus.Cerrado)] = new(AllowOwnerRequester: false, AllowAgent: false, AllowAdmin: true),

            [(TicketStatus.EnProgreso, TicketStatus.EnEsperaCliente)] = new(AllowOwnerRequester: false, AllowAgent: true, AllowAdmin: true),
            [(TicketStatus.EnProgreso, TicketStatus.Resuelto)] = new(AllowOwnerRequester: false, AllowAgent: true, AllowAdmin: true),

            [(TicketStatus.EnEsperaCliente, TicketStatus.EnProgreso)] = new(AllowOwnerRequester: true, AllowAgent: true, AllowAdmin: true),
            [(TicketStatus.EnEsperaCliente, TicketStatus.Resuelto)] = new(AllowOwnerRequester: false, AllowAgent: true, AllowAdmin: true),

            [(TicketStatus.Resuelto, TicketStatus.Cerrado)] = new(AllowOwnerRequester: true, AllowAgent: true, AllowAdmin: true),
            [(TicketStatus.Resuelto, TicketStatus.EnProgreso)] = new(AllowOwnerRequester: true, AllowAgent: true, AllowAdmin: true),
        };

    public static void EnsureCanTransition(
        TicketStatus currentStatus,
        TicketStatus targetStatus,
        UserRole actorRole,
        bool isOwner)
    {
        if (!Enum.IsDefined(targetStatus))
        {
            throw new BusinessRuleException("El estado destino especificado no es válido.");
        }

        if (currentStatus == TicketStatus.Cerrado)
        {
            throw new BusinessRuleException("Un ticket en estado Cerrado es terminal y no admite transiciones.");
        }

        if (!Transitions.TryGetValue((currentStatus, targetStatus), out var permission))
        {
            throw new BusinessRuleException(
                $"No está permitida la transición de estado de '{currentStatus}' a '{targetStatus}'.");
        }

        if (!permission.IsAllowed(actorRole, isOwner))
        {
            throw new ForbiddenException(
                $"No tienes permisos para cambiar el estado del ticket de '{currentStatus}' a '{targetStatus}'.");
        }
    }

    public static bool CanTransition(
        TicketStatus currentStatus,
        TicketStatus targetStatus,
        UserRole actorRole,
        bool isOwner)
    {
        if (!Enum.IsDefined(targetStatus) || currentStatus == TicketStatus.Cerrado)
        {
            return false;
        }

        return Transitions.TryGetValue((currentStatus, targetStatus), out var permission)
            && permission.IsAllowed(actorRole, isOwner);
    }
}
