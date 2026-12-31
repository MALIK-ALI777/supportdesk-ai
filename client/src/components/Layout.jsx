import { NavLink, Outlet, useNavigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext.jsx';
import AssistantWidget from './AssistantWidget.jsx';

export default function Layout() {
  const { user, isStaff, logout } = useAuth();
  const navigate = useNavigate();

  async function handleLogout() {
    await logout();
    navigate('/login');
  }

  return (
    <div className="app-shell">
      <header className="topbar">
        <NavLink to="/" className="brand">
          SupportDesk AI
          <span className="brand-workspace">{user.workspaceName}</span>
        </NavLink>
        <nav className="topnav">
          <NavLink to="/" end>
            Dashboard
          </NavLink>
          <NavLink to="/tickets">Tickets</NavLink>
          <NavLink to="/tickets/new">New ticket</NavLink>
          {isStaff && <NavLink to="/team">Team</NavLink>}
        </nav>
        <div className="topbar-user">
          <span className="user-chip">
            {user.fullName} · {user.role}
          </span>
          <button type="button" className="button button-ghost" onClick={handleLogout}>
            Log out
          </button>
        </div>
      </header>
      <main className="page">
        <Outlet />
      </main>
      <AssistantWidget />
    </div>
  );
}
