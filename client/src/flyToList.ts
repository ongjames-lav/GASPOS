/** A heart leaves the tapped element and lands on the "My list" pill in the header. Skipped for people who ask for less motion. */
export function flyToList(from: Element | null) {
  const target = document.querySelector('[data-wishlist-pill]');
  if (!from || !target || window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;

  const a = from.getBoundingClientRect();
  const b = target.getBoundingClientRect();
  const heart = document.createElement('span');
  heart.textContent = 'favorite';
  heart.className = 'material-symbols-outlined';
  heart.setAttribute('aria-hidden', 'true');
  Object.assign(heart.style, {
    position: 'fixed',
    left: `${a.left + a.width / 2 - 14}px`,
    top: `${a.top + a.height / 2 - 14}px`,
    fontSize: '28px',
    color: 'var(--color-brand, #0A6B45)',
    fontVariationSettings: "'FILL' 1",
    pointerEvents: 'none',
    zIndex: '9999',
  });
  document.body.appendChild(heart);

  const dx = b.left + b.width / 2 - (a.left + a.width / 2);
  const dy = b.top + b.height / 2 - (a.top + a.height / 2);
  const flight = heart.animate(
    [
      { transform: 'translate(0,0) scale(1.6)', opacity: 1 },
      { transform: `translate(${dx * 0.5}px,${dy * 0.5 - 60}px) scale(1.2)`, opacity: 1, offset: 0.5 },
      { transform: `translate(${dx}px,${dy}px) scale(0.5)`, opacity: 0.2 },
    ],
    { duration: 650, easing: 'cubic-bezier(0.4, 0, 0.2, 1)' },
  );
  flight.onfinish = () => heart.remove();
}
