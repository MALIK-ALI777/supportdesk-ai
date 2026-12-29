import { useCallback, useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { ticketsApi } from '../api/client.js';
import { PriorityBadge, StatusBadge } from '../components/Badges.jsx';
import { useAuth } from '../context/AuthContext.jsx';
import { TICKET_PRIORITIES, TICKET_STATUSES, formatDateTime, statusLabel } from '../utils/tickets.js';
import { liveStatusLabel, useTicketRealtime } from '../realtime/useTicketRealtime.js';

export default function TicketsPage() {
  const { isStaff } = useAuth();
  const [tickets, setTickets] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState('');
  const [priority, setPriority] = useState('');
  const [queue, setQueue] = useState('all'); // all | mine | unassigned (staff only)

  const load = useCallback(
    async ({ silent = false } = {}) => {
      if (!silent) setLoading(true);
      try {
        const response = await ticketsApi.list({
          search: search.trim(),
          status,
          priority,
          assignedToMe: queue === 'mine',
          unassignedOnly: queue === 'unassigned',
        });
        setTickets(response);
      } catch (err) {
        setError(err.message);
      } finally {
        if (!silent) setLoading(false);
      }
    },
    [search, status, priority, queue],
  );

  useEffect(() => {
    // Small debounce so typing in the search box does not spam the API.
    const timer = setTimeout(() => load(), 250);
    return () => clearTimeout(timer);
  }, [load]);

  // Live updates: reload silently (keeping the current filters) when
  // any visible ticket changes, debounced for bursts.
  const reloadTimerRef = useRef(null);
  const scheduleReload = useCallback(() => {
    clearTimeout(reloadTimerRef.current);
    reloadTimerRef.current = setTimeout(() => load({ silent: true }), 400);
  }, [load]);
  const { connectionState } = useTicketRealtime({
    onTicketCreated: scheduleReload,
    onTicketUpdated: scheduleReload,
    onTicketDeleted: scheduleReload,
  });

  return (
    <section>
      <div className="page-heading">
        <div>
          <h1>{isStaff ? 'Tickets' : 'My tickets'}</h1>
          <p className="page-subtitle">
            {isStaff
              ? 'Every ticket in the workspace. Customers only ever see their own.'
              : 'Tickets you have raised with the support team.'}
          </p>
          <p className="live-status" role="status">
            {liveStatusLabel(connectionState)}
          </p>
        </div>
        <Link to="/tickets/new" className="button button-primary">
          New ticket
        </Link>
      </div>

      <div className="filter-bar">
        <input
          type="search"
          placeholder="Search title or description…"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
          aria-label="Search tickets"
        />
        <select value={status} onChange={(event) => setStatus(event.target.value)} aria-label="Filter by status">
          <option value="">All statuses</option>
          {TICKET_STATUSES.map((value) => (
            <option key={value} value={value}>
              {statusLabel(value)}
            </option>
          ))}
        </select>
        <select value={priority} onChange={(event) => setPriority(event.target.value)} aria-label="Filter by priority">
          <option value="">All priorities</option>
          {TICKET_PRIORITIES.map((value) => (
            <option key={value} value={value}>
              {value}
            </option>
          ))}
        </select>
        {isStaff && (
          <select value={queue} onChange={(event) => setQueue(event.target.value)} aria-label="Filter by queue">
            <option value="all">All queues</option>
            <option value="mine">Assigned to me</option>
            <option value="unassigned">Unassigned</option>
          </select>
        )}
      </div>

      {error && <p className="form-error" role="alert">{error}</p>}
      {loading && <p className="page-message">Loading tickets…</p>}
      {!loading && !error && tickets.length === 0 && (
        <p className="empty-state">No tickets match these filters.</p>
      )}

      <ul className="ticket-list">
        {tickets.map((ticket) => (
          <li key={ticket.id}>
            <Link to={`/tickets/${ticket.id}`} className="ticket-row">
              <span className="ticket-row-main">
                <span className="ticket-title">#{ticket.id} · {ticket.title}</span>
                <span className="ticket-meta">
                  {isStaff && `${ticket.customerName} · `}
                  {ticket.category ? `${ticket.category} · ` : ''}
                  {ticket.assignedAgentName
                    ? `Assigned to ${ticket.assignedAgentName} · `
                    : 'Unassigned · '}
                  {ticket.messageCount} message{ticket.messageCount === 1 ? '' : 's'} · Updated{' '}
                  {formatDateTime(ticket.updatedAtUtc)}
                </span>
              </span>
              <StatusBadge status={ticket.status} />
              <PriorityBadge priority={ticket.priority} />
            </Link>
          </li>
        ))}
      </ul>
    </section>
  );
}
