import { NavLink } from 'react-router-dom';

/** The Products pages' title: the catalogue and its prices, each a page of its own. */
export function ProductsNav() {
  const link = ({ isActive }: { isActive: boolean }) =>
    `font-serif text-[24px] transition-colors ${isActive ? 'text-on-surface' : 'text-outline hover:text-on-surface'}`;
  return (
    <nav aria-label="Products" className="flex items-baseline gap-6">
      <NavLink to="/products" end className={link}>
        Products
      </NavLink>
      <NavLink to="/products/prices" className={link}>
        Prices
      </NavLink>
    </nav>
  );
}
