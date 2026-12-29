import { useCallback, useEffect, useRef, useState } from 'react';
import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { API_BASE_URL, getAccessToken } from '../api/client.js';

// Live ticket updates over SignalR (Phase 3).
//
// One connection per mounted page. The JWT is supplied through
// accessTokenFactory: SignalR sends it as an Authorization header for
// the negotiate request and as an access_token query-string value on
// the WebSocket (browsers cannot set headers on WebSockets); the API
// only accepts the query-string form on /hubs paths.
//
// If the connection cannot be established the page keeps working over
// REST and connectionState reports 'disconnected' so the UI can say so
// honestly instead of pretending to be live.
//
// Options:
//   ticketId        join this ticket's group for messages/typing
//   onMessage       a TicketMessageResponse pushed live
//   onTicketCreated / onTicketUpdated   a TicketResponse
//   onTicketDeleted a ticket id
//   onTyping        { ticketId, userId, userName, isTyping, isInternalNote }
export function useTicketRealtime({
  ticketId = null,
  onMessage,
  onTicketCreated,
  onTicketUpdated,
  onTicketDeleted,
  onTyping,
} = {}) {
  const [connectionState, setConnectionState] = useState('connecting');
  const connectionRef = useRef(null);

  // Always call the latest handlers without rebuilding the connection
  // on every render.
  const handlersRef = useRef({});
  handlersRef.current = {
    onMessage,
    onTicketCreated,
    onTicketUpdated,
    onTicketDeleted,
    onTyping,
  };

  useEffect(() => {
    let cancelled = false;

    const connection = new HubConnectionBuilder()
      .withUrl(`${API_BASE_URL}/hubs/tickets`, {
        accessTokenFactory: () => getAccessToken() ?? '',
      })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();
    connectionRef.current = connection;

    connection.on('ReceiveMessage', (message) =>
      handlersRef.current.onMessage?.(message),
    );
    connection.on('TicketCreated', (ticket) =>
      handlersRef.current.onTicketCreated?.(ticket),
    );
    connection.on('TicketUpdated', (ticket) =>
      handlersRef.current.onTicketUpdated?.(ticket),
    );
    connection.on('TicketDeleted', (deletedId) =>
      handlersRef.current.onTicketDeleted?.(deletedId),
    );
    connection.on('UserTyping', (typing) =>
      handlersRef.current.onTyping?.(typing),
    );

    async function joinTicket() {
      if (ticketId === null || ticketId === undefined) return;
      try {
        await connection.invoke('JoinTicket', Number(ticketId));
      } catch {
        // Ticket not available to this account; the REST load on the
        // page already reports that. Live updates simply stay off.
      }
    }

    connection.onreconnecting(() => {
      if (!cancelled) setConnectionState('reconnecting');
    });
    connection.onreconnected(async () => {
      // Group membership is per-connection, so rejoin after a drop.
      await joinTicket();
      if (!cancelled) setConnectionState('connected');
    });
    connection.onclose(() => {
      if (!cancelled) setConnectionState('disconnected');
    });

    setConnectionState('connecting');
    connection
      .start()
      .then(async () => {
        await joinTicket();
        if (!cancelled) setConnectionState('connected');
      })
      .catch(() => {
        if (!cancelled) setConnectionState('disconnected');
      });

    return () => {
      cancelled = true;
      connectionRef.current = null;
      if (connection.state === HubConnectionState.Connected) {
        const leave =
          ticketId === null || ticketId === undefined
            ? Promise.resolve()
            : connection.invoke('LeaveTicket', Number(ticketId)).catch(() => {});
        leave.finally(() => connection.stop().catch(() => {}));
      } else {
        connection.stop().catch(() => {});
      }
    };
  }, [ticketId]);

  const sendTyping = useCallback(
    (isTyping, isInternalNote = false) => {
      const connection = connectionRef.current;
      if (
        !connection ||
        ticketId === null ||
        ticketId === undefined ||
        connection.state !== HubConnectionState.Connected
      ) {
        return;
      }
      connection
        .invoke('SendTyping', Number(ticketId), isTyping, isInternalNote)
        .catch(() => {
          // Typing indicators are best-effort; never block the reply.
        });
    },
    [ticketId],
  );

  return { connectionState, sendTyping };
}

export function liveStatusLabel(connectionState) {
  switch (connectionState) {
    case 'connected':
      return 'Live updates on';
    case 'connecting':
      return 'Connecting for live updates…';
    case 'reconnecting':
      return 'Reconnecting…';
    default:
      return 'Live updates off — refresh to see new activity';
  }
}
