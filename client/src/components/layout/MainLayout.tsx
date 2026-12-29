import { useEffect, useState } from 'react';
import { Outlet, useLocation, useNavigate } from 'react-router-dom';
import { getPageTitleByPathname } from '../../config/navigation';
import { useAuth } from '../../context/useAuth';
import { Sidebar } from './Sidebar';
import { Topbar } from './Topbar';

export function MainLayout() {
  const { user, logout } = useAuth();
  const location = useLocation();
  const navigate = useNavigate();

  const [openForPathname, setOpenForPathname] = useState<string | null>(null);
  const isSidebarOpen = openForPathname === location.pathname;

  useEffect(() => {
    if (!isSidebarOpen) {
      return;
    }

    function handleKeyDown(event: KeyboardEvent) {
      if (event.key === 'Escape') {
        setOpenForPathname(null);
      }
    }

    document.addEventListener('keydown', handleKeyDown);
    return () => {
      document.removeEventListener('keydown', handleKeyDown);
    };
  }, [isSidebarOpen]);

  if (!user) {
    return null;
  }

  const pageTitle = getPageTitleByPathname(location.pathname);

  async function handleLogout() {
    await logout();
    navigate('/login', { replace: true });
  }

  return (
    <div className="flex min-h-screen bg-canvas">
      <Sidebar
        userRole={user.role}
        isOpen={isSidebarOpen}
        onClose={() => setOpenForPathname(null)}
      />

      <div className="flex min-w-0 flex-1 flex-col">
        <Topbar
          title={pageTitle}
          user={user}
          unreadCount={0}
          onOpenSidebar={() => setOpenForPathname(location.pathname)}
          onLogout={handleLogout}
        />

        <main className="flex-1 bg-canvas p-4 lg:p-6">
          <Outlet />
        </main>
      </div>
    </div>
  );
}
