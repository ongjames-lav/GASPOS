import type { ReactNode } from 'react';
import { NavLink, Navigate, useLocation } from 'react-router-dom';
import { useAuth } from '../state/auth';
import { AppHeader } from './AppHeader';
import { CollapsibleNav } from './CollapsibleNav';
import { Banner, Icon } from './ui';

export interface MaintenanceSection {
  key: string;
  label: string;
  icon: string;
  to: string;
  /** The permission that opens this section. */
  permission: string;
}

/** The maintenance tables: what the shop is called and looks like, what it sells and charges, who works there and what they may do. */
export const SECTIONS: MaintenanceSection[] = [
  { key: 'business', label: 'Business profile', icon: 'business', to: '/maintenance/business', permission: 'settings.manage' },
  { key: 'stations', label: 'Stations and access', icon: 'location_on', to: '/admin/branches', permission: 'branches.manage' },
  { key: 'fuel', label: 'Fuel grades', icon: 'local_gas_station', to: '/maintenance/fuel', permission: 'products.manage' },
  { key: 'pumps', label: 'Pumps and nozzles', icon: 'oil_barrel', to: '/maintenance/pumps', permission: 'products.manage' },
  { key: 'units', label: 'Units of measure', icon: 'straighten', to: '/maintenance/units', permission: 'products.manage' },
  { key: 'fuel-inventory', label: 'Fuel inventory', icon: 'oil_barrel', to: '/maintenance/fuel-inventory', permission: 'fuel.inventory.manage' },
  { key: 'pts2', label: 'PTS-2 monitoring', icon: 'sensors', to: '/maintenance/pts2', permission: 'fuel.controller.manage' },
  { key: 'products', label: 'Shop products', icon: 'inventory_2', to: '/products', permission: 'products.manage' },
  { key: 'prices', label: 'Shop prices', icon: 'price_change', to: '/products/prices', permission: 'products.manage' },
  { key: 'import', label: 'Import products', icon: 'upload_file', to: '/import', permission: 'products.manage' },
  { key: 'categories', label: 'Shop categories', icon: 'category', to: '/maintenance/categories', permission: 'products.manage' },
  { key: 'modules', label: 'Modules', icon: 'widgets', to: '/maintenance/modules', permission: 'settings.manage' },
  { key: 'tax', label: 'Tax classes', icon: 'percent', to: '/maintenance/tax', permission: 'settings.manage' },
  { key: 'tenders', label: 'Payment methods', icon: 'credit_card', to: '/maintenance/payment-methods', permission: 'settings.manage' },
  { key: 'invoice', label: 'BIR invoice setup', icon: 'receipt_long', to: '/maintenance/invoice', permission: 'settings.manage' },
  { key: 'discounts', label: 'Statutory discounts', icon: 'sell', to: '/maintenance/discounts', permission: 'settings.manage' },
  { key: 'users', label: 'Users', icon: 'badge', to: '/maintenance/users', permission: 'staff.manage' },
  { key: 'roles', label: 'Roles and permissions', icon: 'admin_panel_settings', to: '/maintenance/roles', permission: 'roles.manage' },
  { key: 'licensing', label: 'Employee licensing', icon: 'verified_user', to: '/maintenance/licensing', permission: 'roles.manage' },
  { key: 'sessions', label: 'Active sessions', icon: 'manage_accounts', to: '/admin/sessions', permission: 'sessions.view' },
  { key: 'design', label: 'System design', icon: 'palette', to: '/maintenance/design', permission: 'settings.manage' },
  { key: 'typography', label: 'Typography', icon: 'text_fields', to: '/maintenance/typography', permission: 'settings.manage' },
];

/** A maintenance section: the page header, the list of sections on the left, and the section's own content. */
export function MaintenancePage({ title, actions, children }: { title: string; actions?: ReactNode; children: ReactNode }) {
  const { can } = useAuth();
  const { pathname } = useLocation();

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />
      <main className="mx-auto grid w-full max-w-[1180px] flex-1 grid-cols-1 items-start gap-4 px-6 py-5 lg:grid-cols-[230px_minmax(0,1fr)] lg:gap-6">
        <CollapsibleNav label={title} ariaLabel="Maintenance" className="flex-col gap-2 rounded-[20px] bg-white p-4 shadow-tile lg:sticky lg:top-[92px]">
          {SECTIONS.filter((section) => can(section.permission)).map((section) => (
            <NavLink
              key={section.key}
              to={section.to}
              end={section.key === 'products'}
              className={({ isActive }) =>
                `flex h-12 items-center gap-3 rounded-xl px-3 text-[14px] transition-colors ${
                  isActive || (section.key === 'products' && pathname.startsWith('/products/') && !pathname.startsWith('/products/prices'))
                    ? 'bg-brand-tint font-semibold text-brand' : 'text-on-surface-variant hover:bg-surface-container-low hover:text-on-surface'
                }`
              }
            >
              <Icon name={section.icon} className="flex-shrink-0 text-[22px]" />
              <span className="truncate">{section.label}</span>
            </NavLink>
          ))}
        </CollapsibleNav>

        <section className="flex min-w-0 flex-col gap-4">
          <div className="flex items-center justify-between gap-3">
            <h1 className="font-serif text-[24px] text-on-surface">{title}</h1>
            {actions}
          </div>
          {children}
        </section>
      </main>
    </div>
  );
}

/** /maintenance: the first section this person may open. */
export function MaintenanceHome() {
  const { can } = useAuth();
  const first = SECTIONS.find((section) => can(section.permission));
  if (first) return <Navigate to={first.to} replace />;

  return (
    <div className="mx-auto max-w-[640px] px-6 py-8">
      <Banner icon="lock" tone="warn">
        Your role does not allow any maintenance section.
      </Banner>
    </div>
  );
}
