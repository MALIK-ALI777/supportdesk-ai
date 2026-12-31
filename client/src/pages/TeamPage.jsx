import { useCallback, useEffect, useState } from 'react';
import { Navigate } from 'react-router-dom';
import { workspaceApi } from '../api/client.js';
import { useAuth } from '../context/AuthContext.jsx';

const ROLES = ['Customer', 'Agent', 'Admin'];

export default function TeamPage() {
  const { user, isStaff, isAdmin } = useAuth();
  const [workspace, setWorkspace] = useState(null);
  const [members, setMembers] = useState([]);
  const [error, setError] = useState('');
  const [copied, setCopied] = useState(false);

  const load = useCallback(async () => {
    const [info, people] = await Promise.all([workspaceApi.get(), workspaceApi.members()]);
    setWorkspace(info);
    setMembers(people);
  }, []);

  useEffect(() => {
    if (isStaff) load().catch((err) => setError(err.message));
  }, [isStaff, load]);

  if (!isStaff) return <Navigate to="/" replace />;

  async function run(action) {
    setError('');
    try {
      await action();
      await load();
    } catch (err) {
      setError(err.message);
    }
  }

  async function copyCode() {
    try {
      await navigator.clipboard.writeText(workspace.joinCode);
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
    } catch {
      setError('Could not copy. Select the code and copy it yourself.');
    }
  }

  function replaceCode() {
    if (window.confirm('Replace the invite code? The old code will stop working.')) {
      run(() => workspaceApi.replaceJoinCode());
    }
  }

  return (
    <section>
      <div className="page-heading">
        <div>
          <h1>Team</h1>
          <p className="page-subtitle">
            {workspace ? `Everyone in ${workspace.name}. No other workspace can see them.` : 'Loading…'}
          </p>
        </div>
      </div>

      {error && <p className="form-error" role="alert">{error}</p>}

      {isAdmin && workspace?.joinCode && (
        <article className="card invite-card">
          <div>
            <h2>Invite code</h2>
            <p>People who register with this code join as customers. Change their role below.</p>
          </div>
          <code className="invite-code">{workspace.joinCode}</code>
          <button type="button" className="button" onClick={copyCode}>
            {copied ? 'Copied' : 'Copy'}
          </button>
          <button type="button" className="button button-ghost" onClick={replaceCode}>
            Replace
          </button>
        </article>
      )}

      <ul className="ticket-list">
        {members.map((member) => (
          <li key={member.id} className="ticket-row member-row">
            <span className="ticket-row-main">
              <span className="ticket-title">
                {member.fullName}
                {member.id === user.id && ' (you)'}
              </span>
              <span className="ticket-meta">{member.email}</span>
            </span>
            {isAdmin && member.id !== user.id ? (
              <select
                value={member.role}
                aria-label={`Role of ${member.fullName}`}
                onChange={(event) =>
                  run(() => workspaceApi.changeRole(member.id, event.target.value))
                }
              >
                {ROLES.map((role) => (
                  <option key={role} value={role}>
                    {role}
                  </option>
                ))}
              </select>
            ) : (
              <span className="badge">{member.role}</span>
            )}
          </li>
        ))}
      </ul>
    </section>
  );
}
