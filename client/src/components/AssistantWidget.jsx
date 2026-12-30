import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { assistantApi } from '../api/client.js';

// Chat widget for the RAG assistant. Answers come from the help
// documents only and always show their citations. The mode label is
// honest about how the answer was produced: "llm" is generated text
// grounded in the cited sections, "extractive" is the best-matching
// help section shown as-is (used when no model key is configured).
const MODE_LABELS = {
  llm: 'AI answer from the help docs',
  extractive: 'Closest help section (shown as written)',
  no_match: 'Not covered in the help docs',
};

const SUGGESTIONS = [
  'How do ticket statuses work?',
  'I forgot my password, what can I do?',
  'Who can see internal notes?',
];

export default function AssistantWidget() {
  const [open, setOpen] = useState(false);
  const [messages, setMessages] = useState([]);
  const [draft, setDraft] = useState('');
  const [sending, setSending] = useState(false);
  const [error, setError] = useState(null);
  const listRef = useRef(null);

  useEffect(() => {
    const list = listRef.current;
    if (list) list.scrollTop = list.scrollHeight;
  }, [messages, sending, open]);

  async function ask(question) {
    const trimmed = question.trim();
    if (!trimmed || sending) return;
    setError(null);
    setDraft('');
    setMessages((current) => [...current, { role: 'user', text: trimmed }]);
    setSending(true);
    try {
      const result = await assistantApi.ask(trimmed);
      setMessages((current) => [
        ...current,
        {
          role: 'assistant',
          text: result.answer,
          mode: result.mode,
          citations: result.citations ?? [],
          warning: result.warning ?? null,
        },
      ]);
    } catch (err) {
      setError(err.message);
    } finally {
      setSending(false);
    }
  }

  function handleSubmit(event) {
    event.preventDefault();
    ask(draft);
  }

  return (
    <div className="assistant-widget">
      {open && (
        <section className="assistant-panel" aria-label="Help assistant">
          <header className="assistant-header">
            <div>
              <strong>Help assistant</strong>
              <p>Answers from the help documents, with sources.</p>
            </div>
            <button
              type="button"
              className="button button-ghost"
              onClick={() => setOpen(false)}
              aria-label="Close help assistant"
            >
              ×
            </button>
          </header>

          <div className="assistant-messages" ref={listRef}>
            {messages.length === 0 && (
              <div className="assistant-suggestions">
                <p>Try asking:</p>
                {SUGGESTIONS.map((suggestion) => (
                  <button
                    key={suggestion}
                    type="button"
                    className="assistant-suggestion"
                    onClick={() => ask(suggestion)}
                  >
                    {suggestion}
                  </button>
                ))}
              </div>
            )}
            {messages.map((message, index) => (
              <div
                key={index}
                className={`assistant-message assistant-message-${message.role}`}
              >
                <p>{message.text}</p>
                {message.role === 'assistant' && (
                  <>
                    <p className="assistant-mode">
                      {MODE_LABELS[message.mode] ?? message.mode}
                    </p>
                    {message.warning && (
                      <p className="assistant-warning">{message.warning}</p>
                    )}
                    {message.citations.length > 0 && (
                      <ul className="assistant-citations">
                        {message.citations.map((citation) => (
                          <li key={citation.index}>
                            [{citation.index}] {citation.heading} ·{' '}
                            {citation.source}
                          </li>
                        ))}
                      </ul>
                    )}
                    {message.mode === 'no_match' && (
                      <p className="assistant-mode">
                        <Link to="/tickets/new">Raise a ticket</Link> and a
                        human agent will help.
                      </p>
                    )}
                  </>
                )}
              </div>
            ))}
            {sending && <p className="assistant-mode">Thinking…</p>}
            {error && <p className="form-error">{error}</p>}
          </div>

          <form className="assistant-form" onSubmit={handleSubmit}>
            <input
              value={draft}
              onChange={(event) => setDraft(event.target.value)}
              placeholder="Ask about using SupportDesk…"
              maxLength={1000}
              aria-label="Ask the help assistant"
            />
            <button
              type="submit"
              className="button button-primary"
              disabled={sending || !draft.trim()}
            >
              Ask
            </button>
          </form>
        </section>
      )}
      <button
        type="button"
        className="assistant-toggle button button-primary"
        onClick={() => setOpen((value) => !value)}
        aria-expanded={open}
      >
        {open ? 'Close assistant' : 'Ask assistant'}
      </button>
    </div>
  );
}
