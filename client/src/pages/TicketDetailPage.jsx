import { useCallback, useEffect, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ticketsApi } from '../api/client.js';
import { PriorityBadge, StatusBadge } from '../components/Badges.jsx';
import { useAuth } from '../context/AuthContext.jsx';
import {
  TICKET_PRIORITIES,
  TICKET_STATUSES,
  formatDateTime,
  statusLabel,
} from '../utils/tickets.js';

export default function TicketDetailPage() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { user, isStaff, isAdmin } = useAuth();

  const [ticket, setTicket] = useState(null);
  const [messages, setMessages] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [reply, setReply] = useState('');
  const [isInternalNote, setIsInternalNote] = useState(false);
  const [sending, setSending] = useState(false);
  const [editing, setEditing] = useState(false);
  const [editForm, setEditForm] = useState({ title: '', description: '', category: '', priority: 'Medium' });

  const load = useCallback(async () => {
    const detail = await ticketsApi.getById(id);
    setTicket(detail.ticket);
    setMessages(detail.messages);
    setEditForm({
      title: detail.ticket.title,
      description: detail.ticket.description,
      category: detail.ticket.category ?? '',
      priority: detail.ticket.priority,
    });
  }, [id]);

  useEffect(() => {
    let cancelled = false;
    load()
      .catch((err) => {
        if (!cancelled) {
          setError(
            err.status === 404
              ? 'This ticket does not exist, or it is not visible to your account.'
              : err.message,
          );
        }
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [load]);

  async function runAction(action) {
    setError('');
    try {
      await action();
      await load();
    } catch (err) {
      setError(err.message);
    }
  }

  async function handleReply(event) {
    event.preventDefault();
    setSending(true);
    await runAction(async () => {
      await ticketsApi.addMessage(id, { body: reply.trim(), isInternalNote });
      setReply('');
      setIsInternalNote(false);
    });
    setSending(false);
  }

  async function handleEdit(event) {
    event.preventDefault();
    await runAction(async () => {
      await ticketsApi.update(id, {
        title: editForm.title.trim(),
        description: editForm.description.trim(),
        category: editForm.category.trim(),
        priority: editForm.priority,
      });
      setEditing(false);
    });
  }

  async function handleDelete() {
    if (!window.confirm(`Delete ticket #${id}? This removes the ticket and its messages.`)) {
      return;
    }
    try {
      await ticketsApi.remove(id);
      navigate('/tickets');
    } catch (err) {
      setError(err.message);
    }
  }

  if (loading) return <p className="page-message">Loading ticket…</p>;
  if (!ticket) {
    return (
      <section>
        <p className="form-error" role="alert">{error || 'Ticket not found.'}</p>
        <Link to="/tickets">← Back to tickets</Link>
      </section>
    );
  }

  const isClosed = ticket.status === 'Closed';
  // Customers may only close or reopen their own ticket; staff move
  // tickets through the working statuses. The API enforces this too.
  const statusOptions = isStaff ? TICKET_STATUSES : ['Open', 'Closed'];

  return (
    <section>
      <Link to="/tickets" className="back-link">← Back to tickets</Link>

      <div className="page-heading">
        <div>
          <h1>#{ticket.id} · {ticket.title}</h1>
          <p className="page-subtitle">
            Raised by {ticket.customerName} ({ticket.customerEmail}) ·{' '}
            {formatDateTime(ticket.createdAtUtc)}
          </p>
        </div>
        <div className="badge-group">
          <StatusBadge status={ticket.status} />
          <PriorityBadge priority={ticket.priority} />
        </div>
      </div>

      {error && <p className="form-error" role="alert">{error}</p>}

      <div className="detail-grid">
        <div>
          <article className="card">
            <h2>Description</h2>
            <p className="ticket-description">{ticket.description}</p>
          </article>

          <h2 className="section-heading">Conversation</h2>
          {messages.length === 0 ? (
            <p className="empty-state">No messages yet.</p>
          ) : (
            <ul className="message-list">
              {messages.map((message) => (
                <li
                  key={message.id}
                  className={`message${message.isInternalNote ? ' message-internal' : ''}`}
                >
                  <div className="message-header">
                    <strong>{message.senderName}</strong>
                    <span className="message-role">{message.senderRole}</span>
                    {message.isInternalNote && <span className="badge badge-internal">Internal note</span>}
                    <span className="message-time">{formatDateTime(message.createdAtUtc)}</span>
                  </div>
                  <p>{message.body}</p>
                </li>
              ))}
            </ul>
          )}

          {isClosed ? (
            <p className="empty-state">
              This ticket is closed. Reopen it before adding messages.
            </p>
          ) : (
            <form className="card-form" onSubmit={handleReply}>
              <label>
                {isInternalNote ? 'Internal note (staff only)' : 'Reply'}
                <textarea
                  required
                  rows={4}
                  maxLength={4000}
                  value={reply}
                  onChange={(event) => setReply(event.target.value)}
                  placeholder={
                    isInternalNote
                      ? 'Note for other agents — the customer never sees this.'
                      : 'Write your message…'
                  }
                />
              </label>
              {isStaff && (
                <label className="checkbox-label">
                  <input
                    type="checkbox"
                    checked={isInternalNote}
                    onChange={(event) => setIsInternalNote(event.target.checked)}
                  />
                  Internal note (not visible to the customer)
                </label>
              )}
              <button type="submit" className="button button-primary" disabled={sending}>
                {sending ? 'Sending…' : isInternalNote ? 'Add note' : 'Send reply'}
              </button>
            </form>
          )}
        </div>

        <aside className="card detail-sidebar">
          <h2>Details</h2>
          <dl>
            <dt>Category</dt>
            <dd>{ticket.category || '—'}</dd>
            <dt>Assigned agent</dt>
            <dd>{ticket.assignedAgentName || 'Unassigned'}</dd>
            <dt>Last updated</dt>
            <dd>{formatDateTime(ticket.updatedAtUtc)}</dd>
            {ticket.resolvedAtUtc && (
              <>
                <dt>Resolved</dt>
                <dd>{formatDateTime(ticket.resolvedAtUtc)}</dd>
              </>
            )}
          </dl>

          <label>
            Status
            <select
              value={ticket.status}
              onChange={(event) =>
                runAction(() => ticketsApi.updateStatus(id, event.target.value))
              }
            >
              {statusOptions.map((value) => (
                <option key={value} value={value}>
                  {statusLabel(value)}
                </option>
              ))}
              {!isStaff && !statusOptions.includes(ticket.status) && (
                <option value={ticket.status}>{statusLabel(ticket.status)}</option>
              )}
            </select>
          </label>

          {isStaff && (
            <div className="sidebar-actions">
              {ticket.assignedAgentId === user.id ? (
                <button
                  type="button"
                  className="button"
                  onClick={() => runAction(() => ticketsApi.assign(id, null))}
                >
                  Unassign me
                </button>
              ) : (
                <button
                  type="button"
                  className="button"
                  onClick={() => runAction(() => ticketsApi.assign(id, user.id))}
                >
                  Assign to me
                </button>
              )}
            </div>
          )}

          <div className="sidebar-actions">
            <button type="button" className="button" onClick={() => setEditing((value) => !value)}>
              {editing ? 'Cancel edit' : 'Edit ticket'}
            </button>
            {isAdmin && (
              <button type="button" className="button button-danger" onClick={handleDelete}>
                Delete ticket
              </button>
            )}
          </div>

          {editing && (
            <form className="card-form" onSubmit={handleEdit}>
              <label>
                Title
                <input
                  required
                  maxLength={200}
                  value={editForm.title}
                  onChange={(event) => setEditForm({ ...editForm, title: event.target.value })}
                />
              </label>
              <label>
                Description
                <textarea
                  required
                  rows={5}
                  maxLength={4000}
                  value={editForm.description}
                  onChange={(event) =>
                    setEditForm({ ...editForm, description: event.target.value })
                  }
                />
              </label>
              <label>
                Category
                <input
                  maxLength={80}
                  value={editForm.category}
                  onChange={(event) => setEditForm({ ...editForm, category: event.target.value })}
                />
              </label>
              <label>
                Priority
                <select
                  value={editForm.priority}
                  onChange={(event) => setEditForm({ ...editForm, priority: event.target.value })}
                >
                  {TICKET_PRIORITIES.map((value) => (
                    <option key={value} value={value}>
                      {value}
                    </option>
                  ))}
                </select>
              </label>
              <button type="submit" className="button button-primary">
                Save changes
              </button>
            </form>
          )}
        </aside>
      </div>
    </section>
  );
}
