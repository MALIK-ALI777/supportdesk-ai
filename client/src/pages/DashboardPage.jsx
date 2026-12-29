import { useCallback, useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { ticketsApi } from '../api/client.js';
import { PriorityBadge, StatusBadge } from '../components/Badges.jsx';
import { useAuth } from '../context/AuthContext.jsx';
import { formatDateTime } from '../utils/tickets.js';
import { liveStatusLabel, useTicketRealtime } from '../realtime/useTicketRealtime.js';

export default function DashboardPage() {
  const { user, isStaff } = useAuth();
  const [stats, setStats] = useState(null);
  const [recent, setRecent] = useState([]);
  const [error, setError] = useState('');

  const load = useCallback(async () => {
    const [statsResponse, tickets] = await Promise.all([
      ticketsApi.stats(),
      ticketsApi.list(),
    ]);
    setStats(statsResponse);
    setRecent(tickets.slice(0, 5));
  }, []);

  useEffect(() => {
    let cancelled = false;
    load().catch((err) => {
      if (!cancelled) setError(err.message);
    });
    return () => {
      cancelled = true;
    };
  }, [load]);

  // Live updates: any ticket change refreshes counts and the recent
  // list. Debounced so a burst of events causes one reload.
  const reloadTimerRef = useRef(null);
  const scheduleReload = useCallback(() => {
    clearTimeout(reloadTimerRef.current);
    reloadTimerRef.current = setTimeout(() => {
      load().catch(() => {});
    }, 400);
  }, [load]);
  const { connectionState } = useTicketRealtime({
    onTicketCreated: scheduleReload,
    onTicketUpdated: scheduleReload,
    onTicketDeleted: scheduleReload,
  });

  const cards = stats
    ? [
        { label: isStaff ? 'All tickets' : 'My tickets', value: stats.total },
        { label: 'Open', value: stats.open },
        { label: 'In progress', value: stats.inProgress },
        { label: 'Waiting on customer', value: stats.waitingOnCustomer },
        { label: 'Resolved', value: stats.resolved },
        { label: 'Closed', value: stats.closed },
        ...(isStaff
          ? [
              { label: 'Unassigned', value: stats.unassigned },
              { label: 'Assigned to me', value: stats.assignedToMe },
            ]
          : []),
      ]
    : [];

  return (
    <section>
      <div className="page-heading">
        <div>
          <h1>Dashboard</h1>
          <p className="page-subtitle">
            {isStaff
              ? `Welcome back, ${user.fullName}. Here is the current state of the queue.`
              : `Welcome back, ${user.fullName}. Here are your support tickets.`}
          </p>
          <p className="live-status" role="status">
            {liveStatusLabel(connectionState)}
          </p>
        </div>
        <Link to="/tickets/new" className="button button-primary">
          New ticket
        </Link>
      </div>

      {error && <p className="form-error" role="alert">{error}</p>}

      <div className="stat-grid">
        {cards.map((card) => (
          <div key={card.label} className="stat-card">
            <span className="stat-value">{card.value}</span>
            <span className="stat-label">{card.label}</span>
          </div>
        ))}
        {!stats && !error && <p className="page-message">Loading ticket counts…</p>}
      </div>

      <h2 className="section-heading">Recently updated</h2>
      {recent.length === 0 ? (
        <p className="empty-state">
          No tickets yet. <Link to="/tickets/new">Create the first one</Link>.
        </p>
      ) : (
        <ul className="ticket-list">
          {recent.map((ticket) => (
            <li key={ticket.id}>
              <Link to={`/tickets/${ticket.id}`} className="ticket-row">
                <span className="ticket-row-main">
                  <span className="ticket-title">#{ticket.id} · {ticket.title}</span>
                  <span className="ticket-meta">
                    {isStaff ? `${ticket.customerName} · ` : ''}
                    Updated {formatDateTime(ticket.updatedAtUtc)}
                  </span>
                </span>
                <StatusBadge status={ticket.status} />
                <PriorityBadge priority={ticket.priority} />
              </Link>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
