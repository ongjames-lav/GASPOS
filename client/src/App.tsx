import { Suspense, lazy, useEffect } from 'react';
import { BrowserRouter, Navigate, Outlet, Route, Routes, useLocation, useNavigate, useParams } from 'react-router-dom';
import { api } from './api';
import { BASE } from './paths';
import { AuthProvider, useAuth } from './state/auth';
import { SettingsProvider, useSettings } from './state/settings';
import { OrderProvider } from './state/order';
import { StaffShell } from './components/SidePanel';
import { stationHome } from './components/navMenu';
import { useIdleTimer } from './hooks';
import { Banner, Spinner, SystemLogo } from './components/ui';
import { FormPage } from './components/FormPage';
import { SignIn } from './screens/SignIn';
import { SetPassword } from './screens/SetPassword';
import { Register } from './screens/Register';
import { Settings, Shifts } from './screens/Settings';
import { Profile } from './screens/Profile';
import { Invoice } from './screens/Invoice';
import { InvoiceSetup } from './screens/maintenance/InvoiceSetup';
import { MaintenanceHome } from './components/MaintenancePage';
import { FuelSetup, GasModules, GasLicensing, Units } from './screens/maintenance/FuelSetup';
import { Typography } from './screens/maintenance/Typography';
import { FuelReport } from './screens/FuelReport';
import { CustomerDisplay } from './screens/CustomerDisplay';

const TodayOrders = lazy(() => import('./screens/TodayOrders').then((m) => ({ default: m.TodayOrders })));
const Dashboard = lazy(() => import('./screens/Dashboard').then((m) => ({ default: m.Dashboard })));
const Products = lazy(() => import('./screens/Products').then((m) => ({ default: m.Products })));
const ProductEdit = lazy(() => import('./screens/ProductEdit').then((m) => ({ default: m.ProductEdit })));
const Import = lazy(() => import('./screens/Import').then((m) => ({ default: m.Import })));
const Audit = lazy(() => import('./screens/Audit').then((m) => ({ default: m.Audit })));
const Reports = lazy(() => import('./screens/Reports').then((m) => ({ default: m.Reports })));
const ReadingPrint = lazy(() => import('./screens/ReadingPrint').then((m) => ({ default: m.ReadingPrint })));
const Business = lazy(() => import('./screens/maintenance/Business').then((m) => ({ default: m.Business })));
const Design = lazy(() => import('./screens/maintenance/Design').then((m) => ({ default: m.Design })));
const Tax = lazy(() => import('./screens/maintenance/Tax').then((m) => ({ default: m.Tax })));
const PaymentMethods = lazy(() => import('./screens/maintenance/PaymentMethods').then((m) => ({ default: m.PaymentMethods })));
const Discounts = lazy(() => import('./screens/maintenance/Discounts').then((m) => ({ default: m.Discounts })));
const Categories = lazy(() => import('./screens/maintenance/Categories').then((m) => ({ default: m.Categories })));
const Users = lazy(() => import('./screens/maintenance/Users').then((m) => ({ default: m.Users })));
const UserEdit = lazy(() => import('./screens/maintenance/UserEdit').then((m) => ({ default: m.UserEdit })));
const Roles = lazy(() => import('./screens/maintenance/Roles').then((m) => ({ default: m.Roles })));
const Returns = lazy(() => import('./screens/Returns').then((m) => ({ default: m.Returns })));
const Customers = lazy(() => import('./screens/Customers').then((m) => ({ default: m.Customers })));
const Prices = lazy(() => import('./screens/Prices').then((m) => ({ default: m.Prices })));
const ClientEdit = lazy(() => import('./screens/ClientEdit').then((m) => ({ default: m.ClientEdit })));
const Branches = lazy(() => import('./screens/admin/Branches').then((m) => ({ default: m.Branches })));
const Sessions = lazy(() => import('./screens/admin/Sessions').then((m) => ({ default: m.Sessions })));
const FuelOperations = lazy(() => import('./screens/maintenance/FuelOperations').then((m) => ({ default: m.FuelOperations })));
const Pts2Monitoring = lazy(() => import('./screens/maintenance/FuelOperations').then((m) => ({ default: m.Pts2Monitoring })));

function ReceiptRedirect() {
  const { number = '' } = useParams();
  return <Navigate to={`/invoice/${encodeURIComponent(number)}`} replace />;
}

function Home() {
  return <Navigate to={stationHome(useAuth().can)} replace />;
}

function Need({ permission }: { permission: string }) {
  const { can } = useAuth();
  return permission.split('|').some(can) ? <Outlet /> : (
    <FormPage title="No access" back="/" backLabel="station home">
      <Banner icon="lock" tone="warn">Your role does not allow this page. Permissions are set under Maintenance.</Banner>
    </FormPage>
  );
}

function Splash() {
  return (
    <div className="flex min-h-dvh flex-col items-center justify-center gap-4 bg-surface">
      <SystemLogo className="h-12" />
      <Spinner label="Loading the station" />
    </div>
  );
}

function RequireStaff() {
  const { associate, mode, loading, signOut } = useAuth();
  const { settings } = useSettings();
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const cashierScreen = pathname === '/register' || pathname === '/counter/display';

  useEffect(() => {
    if (!associate || mode !== 'staff') return;
    const ping = () => void api.ping().catch(() => undefined);
    ping();
    const timer = window.setInterval(ping, 60_000);
    return () => window.clearInterval(timer);
  }, [associate, mode]);

  useIdleTimer(() => {
    navigate('/signin', { replace: true });
    void signOut('idle');
  }, Math.max(settings.idleTimeoutMinutes, 1) * 60_000,
  Boolean(associate) && mode === 'staff' && !cashierScreen && settings.idleTimeoutMinutes > 0);

  if (loading) return <Splash />;
  if (!associate) return <Navigate to="/signin" replace />;
  if (mode !== 'staff') return (
    <main className="mx-auto mt-16 max-w-md rounded-2xl bg-white p-6 shadow-tile">
      <h1 className="font-serif text-2xl">Sign in to the station</h1>
      <button type="button" className="mt-4 rounded-xl bg-brand px-4 py-3 text-white" onClick={() => void signOut()}>End previous session</button>
    </main>
  );
  if (associate.needsPassword) return <SetPassword />;
  return <StaffShell />;
}

function AppRoutes() {
  return (
    <Suspense fallback={<Splash />}>
      <Routes>
        <Route path="/signin" element={<SignIn />} />
        <Route element={<RequireStaff />}>
          <Route path="/" element={<Home />} />
          <Route element={<Need permission="register.use|counter.use" />}>
            <Route path="/register" element={<Register />} />
            <Route path="/counter/display" element={<CustomerDisplay />} />
          </Route>
          <Route element={<Need permission="till.manage|fuel.reconciliation.approve" />}>
            <Route path="/shifts" element={<Shifts />} />
          </Route>
          <Route element={<Need permission="dashboard.view" />}>
            <Route path="/dashboard" element={<Dashboard />} />
          </Route>
          <Route element={<Need permission="counter.use|dashboard.view|register.use" />}>
            <Route path="/today" element={<TodayOrders />} />
          </Route>
          <Route element={<Need permission="customers.use" />}>
            <Route path="/customers" element={<Customers />} />
            <Route path="/customers/new" element={<ClientEdit />} />
            <Route path="/customers/:id/edit" element={<ClientEdit />} />
          </Route>
          <Route element={<Need permission="returns.use" />}>
            <Route path="/returns" element={<Returns />} />
          </Route>
          <Route path="/invoice/:number" element={<Invoice />} />
          <Route path="/receipt/:number" element={<ReceiptRedirect />} />
          <Route element={<Need permission="audit.view" />}>
            <Route path="/audit" element={<Audit />} />
            <Route path="/reports" element={<Navigate to="/reports/sales" replace />} />
            <Route path="/reports/:key" element={<Reports />} />
          </Route>
          <Route element={<Need permission="audit.view|till.manage|fuel.reconciliation.approve" />}>
            <Route path="/reading/:id" element={<ReadingPrint />} />
            <Route path="/z-reading/:id" element={<ReadingPrint z />} />
            <Route path="/reports/fuel-reconciliation" element={<FuelReport />} />
          </Route>
          <Route path="/maintenance" element={<MaintenanceHome />} />
          <Route element={<Need permission="settings.manage" />}>
            <Route path="/maintenance/business" element={<Business />} />
            <Route path="/maintenance/design" element={<Design />} />
            <Route path="/maintenance/typography" element={<Typography />} />
            <Route path="/maintenance/modules" element={<GasModules />} />
            <Route path="/maintenance/tax" element={<Tax />} />
            <Route path="/maintenance/discounts" element={<Discounts />} />
            <Route path="/maintenance/invoice" element={<InvoiceSetup />} />
            <Route path="/maintenance/payment-methods" element={<PaymentMethods />} />
          </Route>
          <Route element={<Need permission="products.manage" />}>
            <Route path="/import" element={<Import />} />
            <Route path="/products" element={<Products />} />
            <Route path="/products/prices" element={<Prices />} />
            <Route path="/products/:id" element={<ProductEdit />} />
            <Route path="/maintenance/categories" element={<Categories />} />
            <Route path="/maintenance/fuel" element={<FuelSetup />} />
            <Route path="/maintenance/pumps" element={<FuelSetup pumps />} />
            <Route path="/maintenance/units" element={<Units />} />
          </Route>
          <Route element={<Need permission="fuel.inventory.manage|audit.view" />}>
            <Route path="/maintenance/fuel-inventory" element={<FuelOperations />} />
          </Route>
          <Route element={<Need permission="fuel.controller.manage" />}>
            <Route path="/maintenance/pts2" element={<Pts2Monitoring />} />
          </Route>
          <Route element={<Need permission="branches.manage" />}>
            <Route path="/admin/branches" element={<Branches />} />
          </Route>
          <Route element={<Need permission="sessions.view" />}>
            <Route path="/admin/sessions" element={<Sessions />} />
          </Route>
          <Route element={<Need permission="staff.manage" />}>
            <Route path="/maintenance/users" element={<Users />} />
            <Route path="/maintenance/users/:id" element={<UserEdit />} />
          </Route>
          <Route element={<Need permission="roles.manage" />}>
            <Route path="/maintenance/roles" element={<Roles />} />
            <Route path="/maintenance/licensing" element={<GasLicensing />} />
          </Route>
          <Route path="/settings" element={<Settings />} />
          <Route path="/profile" element={<Profile />} />
          <Route path="/orders/*" element={<Navigate to="/today" replace />} />
          <Route path="/staff/*" element={<Navigate to="/maintenance/users" replace />} />
          <Route path="*" element={<Home />} />
        </Route>
      </Routes>
    </Suspense>
  );
}

export function App() {
  return (
    <BrowserRouter basename={BASE}>
      <SettingsProvider>
        <AuthProvider>
          <OrderProvider>
            <AppRoutes />
          </OrderProvider>
        </AuthProvider>
      </SettingsProvider>
    </BrowserRouter>
  );
}
