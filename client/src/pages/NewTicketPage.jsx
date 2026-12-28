import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { ticketsApi } from '../api/client.js';
import { TICKET_PRIORITIES } from '../utils/tickets.js';

export default function NewTicketPage() {
  const navigate = useNavigate();
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [category, setCategory] = useState('');
  const [priority, setPriority] = useState('Medium');
  const [error, setError] = useState('');
  const [submitting, setSubmitting] = useState(false);

  async function handleSubmit(event) {
    event.preventDefault();
    setError('');
    setSubmitting(true);
    try {
      const ticket = await ticketsApi.create({
        title: title.trim(),
        description: description.trim(),
        category: category.trim() || null,
        priority,
      });
      navigate(`/tickets/${ticket.id}`);
    } catch (err) {
      setError(err.message);
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <section className="narrow">
      <h1>New ticket</h1>
      <p className="page-subtitle">Describe the problem and the support team will pick it up.</p>
      <form className="card-form" onSubmit={handleSubmit}>
        {error && <p className="form-error" role="alert">{error}</p>}
        <label>
          Title
          <input
            required
            maxLength={200}
            value={title}
            onChange={(event) => setTitle(event.target.value)}
            placeholder="Short summary of the problem"
          />
        </label>
        <label>
          Description
          <textarea
            required
            rows={6}
            maxLength={4000}
            value={description}
            onChange={(event) => setDescription(event.target.value)}
            placeholder="What happened, what did you expect, and what have you tried?"
          />
        </label>
        <div className="form-row">
          <label>
            Category (optional)
            <input
              maxLength={80}
              value={category}
              onChange={(event) => setCategory(event.target.value)}
              placeholder="e.g. Billing, Login, Bug"
            />
          </label>
          <label>
            Priority
            <select value={priority} onChange={(event) => setPriority(event.target.value)}>
              {TICKET_PRIORITIES.map((value) => (
                <option key={value} value={value}>
                  {value}
                </option>
              ))}
            </select>
          </label>
        </div>
        <button type="submit" className="button button-primary" disabled={submitting}>
          {submitting ? 'Creating…' : 'Create ticket'}
        </button>
      </form>
    </section>
  );
}
