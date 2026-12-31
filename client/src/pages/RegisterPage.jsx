import { useState } from 'react';
import { Link, Navigate, useNavigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext.jsx';

export default function RegisterPage() {
  const { user, register } = useAuth();
  const navigate = useNavigate();
  const [fullName, setFullName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  // Either start a new workspace (you become its admin) or join one with
  // an invite code (you join as a customer). The API decides the role.
  const [mode, setMode] = useState('create');
  const [workspaceName, setWorkspaceName] = useState('');
  const [joinCode, setJoinCode] = useState('');
  const [error, setError] = useState('');
  const [submitting, setSubmitting] = useState(false);

  if (user) return <Navigate to="/" replace />;

  async function handleSubmit(event) {
    event.preventDefault();
    setError('');
    setSubmitting(true);
    try {
      await register({
        fullName: fullName.trim(),
        email: email.trim(),
        password,
        ...(mode === 'create'
          ? { workspaceName: workspaceName.trim() }
          : { joinCode: joinCode.trim() }),
      });
      navigate('/', { replace: true });
    } catch (err) {
      setError(err.message);
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <main className="auth-page">
      <form className="auth-card" onSubmit={handleSubmit}>
        <h1>Create your account</h1>
        <p className="auth-subtitle">Start a support desk for your company, or join one you were invited to.</p>
        <div className="mode-switch" role="group" aria-label="How to register">
          <button
            type="button"
            className={`button${mode === 'create' ? ' button-primary' : ''}`}
            aria-pressed={mode === 'create'}
            onClick={() => setMode('create')}
          >
            Create a workspace
          </button>
          <button
            type="button"
            className={`button${mode === 'join' ? ' button-primary' : ''}`}
            aria-pressed={mode === 'join'}
            onClick={() => setMode('join')}
          >
            Join with a code
          </button>
        </div>
        {error && <p className="form-error" role="alert">{error}</p>}
        <label>
          Full name
          <input
            required
            maxLength={150}
            autoComplete="name"
            value={fullName}
            onChange={(event) => setFullName(event.target.value)}
          />
        </label>
        <label>
          Email
          <input
            type="email"
            required
            autoComplete="email"
            value={email}
            onChange={(event) => setEmail(event.target.value)}
          />
        </label>
        <label>
          Password (at least 8 characters)
          <input
            type="password"
            required
            minLength={8}
            autoComplete="new-password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
          />
        </label>
        {mode === 'create' ? (
          <label>
            Company or workspace name
            <input
              required
              maxLength={100}
              autoComplete="organization"
              value={workspaceName}
              onChange={(event) => setWorkspaceName(event.target.value)}
            />
          </label>
        ) : (
          <label>
            Invite code (from your workspace admin)
            <input
              required
              maxLength={20}
              autoCapitalize="characters"
              spellCheck={false}
              value={joinCode}
              onChange={(event) => setJoinCode(event.target.value.toUpperCase())}
            />
          </label>
        )}
        <button type="submit" className="button button-primary" disabled={submitting}>
          {submitting ? 'Creating account…' : 'Register'}
        </button>
        <p className="auth-switch">
          Already have an account? <Link to="/login">Log in</Link>
        </p>
      </form>
    </main>
  );
}
