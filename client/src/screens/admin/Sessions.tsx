import { useEffect } from 'react';
import { api } from '../../api';
import { useAsync } from '../../hooks';
import { apiUrl } from '../../paths';
import { AdminPage } from '../../components/AdminPage';
import { Banner, EmptyState, Spinner } from '../../components/ui';
import { useScope } from './business';

const time = new Intl.DateTimeFormat(undefined, { hour: 'numeric', minute: '2-digit' });

/** "Just now", "4 min ago": how long since this tablet last said it was still there. */
function ago(iso: string, now: number): string {
  const minutes = Math.floor((now - Date.parse(iso)) / 60_000);
  return minutes < 1 ? 'just now' : minutes === 1 ? '1 min ago' : `${minutes} min ago`;
}

/** Who is signed in right now: it updates when someone signs in or out, and "last seen" refreshes by itself. */
export function Sessions() {
  const { business } = useScope();
  const list = useAsync(() => api.activeSessions(business ?? undefined), `sessions:${business}`, { keepPrevious: true });
  const reload = list.reload;

  useEffect(() => {
    const path = `api/sessions/stream${business ? `?business=${encodeURIComponent(business)}` : ''}`;
    const stream = new EventSource(apiUrl(path), { withCredentials: true });
    stream.addEventListener('sessions', () => reload());
    const timer = window.setInterval(() => reload(), 20_000);
    return () => {
      stream.close();
      window.clearInterval(timer);
    };
  }, [business, reload]);

  const rows = list.data ?? [];
  const now = Date.now();
  return (
    <AdminPage title="Signed in now" pickBusiness>
      {list.error && <Banner icon="error">{list.error}</Banner>}
      {list.loading && !list.data && <Spinner label="Loading who is signed in" />}
      {list.data && rows.length === 0 && <EmptyState icon="badge" title="Nobody is signed in" hint="People appear here as they sign in, and leave when they sign out or close the tablet." />}
      {rows.length > 0 && (
        <section className="flex flex-col gap-2 rounded-[18px] bg-white p-4 shadow-tile">
          <p className="text-[13px] text-outline">
            {rows.length} {rows.length === 1 ? 'person' : 'people'} signed in. Sign-ins and sign-outs are in the audit trail under Sign-ins.
          </p>
          <ul className="flex flex-col gap-2">
            {rows.map((s) => (
              <li key={s.id} className="grid grid-cols-1 items-center gap-1 rounded-xl bg-surface-container-low px-4 py-3 text-[14px] sm:grid-cols-[minmax(0,1.3fr)_minmax(0,1fr)_minmax(0,1fr)_110px]">
                <span className="truncate font-medium text-on-surface" title={s.device}>
                  {s.name} <span className="text-[12px] font-normal text-outline">device {s.device.slice(-4)}</span>
                </span>
                <span className="truncate text-on-surface-variant">{s.branchName}</span>
                <span className="tnum text-on-surface-variant">Since {time.format(new Date(s.signedInAt))}</span>
                <span className="tnum text-outline sm:text-right">{ago(s.lastSeenAt, now)}</span>
              </li>
            ))}
          </ul>
        </section>
      )}
    </AdminPage>
  );
}
