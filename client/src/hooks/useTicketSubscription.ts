import { useEffect } from 'react';
import { useSignalR } from '../context/useSignalR';

export function useTicketSubscription(ticketId: string | null | undefined): void {
  const { joinTicket, leaveTicket } = useSignalR();

  useEffect(() => {
    const normalizedId = ticketId?.trim();
    if (!normalizedId) {
      return;
    }

    joinTicket(normalizedId);

    return () => {
      leaveTicket(normalizedId);
    };
  }, [ticketId, joinTicket, leaveTicket]);
}
